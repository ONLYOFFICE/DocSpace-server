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

namespace ASC.Files.Tests.Tests._05_Features.SearchIndex;

/// <summary>
/// A search by a word of the text of a file. Only the index knows the text: when the index does not answer or its answer
/// cannot be read, the listing falls back to the titles in the database and the file is not found. So this is the search
/// that shows a broken query of the index, which a search by a title hides behind that fallback.
/// </summary>
[Trait("Category", "Search")]
[Trait("Feature", "Files")]
public class FileContentSearchTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task ListFolder_ByAWordOfTheText_FindsOnlyTheFileThatHoldsIt()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _filesClient.Authenticate(Owner);

        var folder = await CreateFolderInMy("Autotest content search", Owner);

        // A word no title holds, in the text of a .docx.
        var word = "zq" + Guid.NewGuid().ToString("N");
        var withTheWord = await _06_Operations.OperationFileBytes.UploadAsync(_filesOperationsApi, folder.Id, "Autotest with the word.docx", Docx($"The report mentions {word} once."), true, ct);
        await _06_Operations.OperationFileBytes.UploadAsync(_filesOperationsApi, folder.Id, "Autotest without the word.docx", Docx("The report mentions nothing."), true, ct);

        // Act: the text reaches the index after the upload has answered
        var deadline = DateTime.UtcNow.AddSeconds(60);
        List<int> found;

        while (true)
        {
            var listing = (await _foldersApi.GetFolderByFolderIdAsync(folder.Id, filterValue: word, cancellationToken: ct)).Response;
            found = [.. (listing.Files ?? []).OfType<FileDto>().Select(file => file.Id)];

            if (found.Count > 0 || DateTime.UtcNow >= deadline)
            {
                break;
            }

            await Task.Delay(500, ct);
        }

        // Assert: the file without the word is in the same folder and is not in the answer
        found.Should().Equal(withTheWord.File.Id);
    }

    // The smallest .docx the text extraction reads: one paragraph.
    internal static byte[] Docx(string text)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            Write(archive, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Write(archive, "word/document.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:body></w:document>""");
        }

        return stream.ToArray();
    }

    private static void Write(ZipArchive archive, string name, string xml)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));

        writer.Write(xml);
    }
}
