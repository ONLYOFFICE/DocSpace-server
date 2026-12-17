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

namespace ASC.Files.Tests.Tests._01_Files.Create;

/// <summary>
/// <c>createFile</c> and <c>createFileInMyDocuments</c> with a <c>formUrl</c>, the address of a template file the
/// catalog of the template gallery posts: the server downloads it only under the trusted address of the gallery's files
/// (<c>files:oform:trustedUrl</c> of buildtools/config, which the stack reads), and refuses any other address with 400
/// before a request.
/// </summary>
/// <remarks>
/// The stack does not reach the gallery's file host, so these tests pin what is decided before the download: the
/// refused addresses, the length of the field, an empty <c>formUrl</c> and a <c>formId</c> of an older client. The
/// download itself, the 404 of an installation without a trusted address and the 502 of a failed download are covered
/// by the unit tests of the gallery client (OFormRequestManagerTests). <c>formUrl</c> is not in the SDK until the SDKs
/// are regenerated, and a <c>formId</c> is a field the SDK no longer has, so the calls go through RawApiClient.
/// </remarks>
[Trait("Bug", "78009")]
[Trait("Feature", "Files")]
public class FileCreateFromGalleryTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string TrustedUrl = "https://static-oforms.onlyoffice.com/files/";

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

        await AssertBlankDocxAsync(response, folderId);
    }

    [Fact]
    public async Task CreateFile_FormIdWithoutFormUrl_IsIgnoredAndCreatesTheBlankFile()
    {
        // An older client sends the catalog id it used to: the field is unknown now, and the file is the blank one
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);

        using var response = await PostAsync($"api/2.0/files/{folderId}/file",
            new { title = "Autotest Gallery Old Client.docx", formId = 21 });

        await AssertBlankDocxAsync(response, folderId);
    }

    [Fact]
    public async Task CreateFileInMyDocuments_FormUrlOnAnotherHost_Returns400()
    {
        await _filesClient.Authenticate(Owner);

        using var response = await PostAsync("api/2.0/files/@my/file",
            new { title = "Autotest Gallery Form.pdf", formUrl = "https://templates.example.com/files/en/pdf/83312.pdf" });

        await AssertRefusedAddressAsync(response);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, object body)
    {
        return await new RawApiClient(_filesClient).PostAsync(path, body, TestContext.Current.CancellationToken);
    }

    private static async Task AssertRefusedAddressAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.Should().Contain(RefusedAddress).And.NotContain("2048");
    }

    /// <summary>
    /// The created file has the bytes of a DOCX created by title alone: the blank template of the caller.
    /// </summary>
    private async Task AssertBlankDocxAsync(HttpResponseMessage response, int folderId)
    {
        var token = TestContext.Current.CancellationToken;
        var created = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, token);
        var blank = (await _filesApi.CreateFileAsync(folderId, new CreateFileRequest("Autotest Gallery Blank.docx"), token)).Response;

        var content = await DownloadAsync(created.GetProperty("id").GetInt32());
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
