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

namespace ASC.AI.Tests.Tests.AttachmentTests;

/// <summary>
/// The text of a <c>.txt</c>, <c>.md</c>, <c>.json</c> or <c>.csv</c> attachment: the file's bytes read as UTF-8 by the
/// portal itself, never handed to an extractor, and refused when the first 8192 characters hold a C0 control character
/// that text files do not carry.
/// </summary>
[Trait("Category", "Attachments")]
[Trait("Feature", "AI/Attachments")]
public class AttachmentPlainTextTests(AspireAppFixture fixture) : AttachmentTestBase(fixture)
{
    private const int CheckedPrefixLength = 8192;

    public static TheoryData<string> BinaryUnderATextName { get; } = ["zip-signature", "renamed-docx"];

    [Fact]
    public async Task SaveFile_Utf8Text_ComesBackUnchanged()
    {
        // Leading and trailing whitespace, CRLF, a blank line, Cyrillic and an emoji: the draft is the file's own text, not
        // a normalised copy of it.
        const string text = "  Первая строка\r\n\r\n\tвторая — with an emoji 🙂\n\n";
        var stored = await UploadTextAsync(Owner, "@my", $"autotest-utf8-{Suffix()}.txt", text);

        var attached = await AttachByIdAsync(stored.Id, stored.Title);

        attached.Status.Should().Be(200, attached.Error);
        attached.Data!.Content.Should().Be(text);
        (await ExpectStoredAsync(attached.Data.Id, "the UTF-8 draft")).Content.Should().Be(text);
    }

    [Fact]
    public async Task SaveFile_CsvInWindows1251_ComesBackWithAReplacementCharacterPerByte()
    {
        // The Russian word "privet" as a Russian-locale Excel saves it: one byte per letter and no byte order mark. None of the six bytes
        // starts a valid UTF-8 sequence before the next one, so each becomes one U+FFFD.
        byte[] cyrillic = [0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2];
        byte[] bytes = [.. "id,name\n1,"u8, .. cyrillic, .. "\n"u8];
        var expected = $"id,name\n1,{new string('\uFFFD', cyrillic.Length)}\n";
        var stored = await UploadStoredAsync(Owner, "@my", $"autotest-cp1251-{Suffix()}.csv", bytes, "text/csv");

        var attached = await AttachByIdAsync(stored.Id, stored.Title);

        attached.Status.Should().Be(200, attached.Error);
        attached.Data!.Content.Should().Be(expected);
        (await ExpectStoredAsync(attached.Data.Id, "the Windows-1251 draft")).Content.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(BinaryUnderATextName))]
    public async Task SaveFile_BinaryBytesUnderATxtName_AreRefused(string label)
    {
        var marker = $"DOCX-{Suffix().ToUpperInvariant()}";
        var bytes = label == "zip-signature"
            ? CreateZip(("notes.txt", marker))
            : CreateDocx(marker);

        if (label == "renamed-docx")
        {
            // Control: the same bytes under their own name are a document the portal reads, so the 400 below is about
            // the .txt name and not about bytes it cannot parse.
            var docx = await UploadStoredAsync(Owner, "@my", $"autotest-real-{Suffix()}.docx", bytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
            var read = await AttachByIdAsync(docx.Id, docx.Title);
            read.Status.Should().Be(200, $"the control .docx: {read.Error}");
            read.Data!.Content.Should().Contain(marker);
        }

        byte[] withoutControls = [.. bytes.Select(value => value < 0x20 ? (byte)' ' : value)];
        var printable = await UploadStoredAsync(Owner, "@my", $"autotest-{label}-{Suffix()}.txt", withoutControls, "text/plain");
        var accepted = await AttachByIdAsync(printable.Id, printable.Title);
        accepted.Status.Should().Be(200, $"the same bytes with a space for each control character: {accepted.Error}");
        accepted.Data!.Content.Should().StartWith("PK");

        var disguised = await UploadStoredAsync(Owner, "@my", $"autotest-{label}-{Suffix()}.txt", bytes, "text/plain");

        var refused = await AttachByIdAsync(disguised.Id, disguised.Title);

        // No draft came back, so there is nothing to poll for: the text is read before anything is stored.
        refused.Status.Should().Be(400, $"{label} under a .txt name");
        refused.Error.Should().Be("Bad Request");
        refused.Data.Should().BeNull();
    }

    [Fact]
    public async Task SaveFilesMany_BatchHoldingBinaryBytesUnderATxtName_IsRefusedWhole()
    {
        const string text = "an ordinary text file";
        var readable = await UploadTextAsync(Owner, "@my", $"autotest-batch-text-{Suffix()}.txt", text);
        var disguised = await UploadStoredAsync(Owner, "@my", $"autotest-batch-zip-{Suffix()}.txt", CreateZip(("notes.txt", text)), "text/plain");

        // Control: the readable file attaches on its own, so the refusal below is about the other one.
        var alone = await SaveFilesManyAsync([readable.Id]);
        alone.Status.Should().Be(200, alone.Error);
        alone.Data!.Should().ContainSingle().Which.Content.Should().Be(text);

        var refused = await SaveFilesManyAsync([readable.Id, disguised.Id]);

        refused.Status.Should().Be(400, "a batch holding ZIP bytes under a .txt name");
        refused.Error.Should().Be("Bad Request");
        refused.Data.Should().BeNull();
    }

    [Theory]
    [InlineData(CheckedPrefixLength - 1, 400)]
    [InlineData(CheckedPrefixLength, 200)]
    public async Task SaveFile_ControlCharacterAtTheEdgeOfTheCheckedPrefix(int index, int expected)
    {
        // ASCII only, so the index of a character is the index of its byte: index 8191 is the 8192nd character, the last
        // one checked, and index 8192 the first one past it.
        var text = $"{new string('a', index)}\u0001tail";
        var stored = await UploadTextAsync(Owner, "@my", $"autotest-control-{index}-{Suffix()}.txt", text);

        var attached = await AttachByIdAsync(stored.Id, stored.Title);

        attached.Status.Should().Be(expected, $"U+0001 at index {index}: {attached.Error}");

        if (expected == 200)
        {
            attached.Data!.Content.Should().Be(text, "a control character past the checked prefix is kept as it is");
        }
        else
        {
            attached.Data.Should().BeNull();
        }
    }

    [Fact]
    public async Task SaveFile_ControlCharactersTextFilesCarry_AreAccepted()
    {
        // Tab, line feed, vertical tab, form feed, carriage return, Ctrl-Z and escape, each in the checked prefix.
        const string text = "tab\there\nline\u000Bvertical\u000Cform\rreturn\u001Aeof\u001B[0mcolour";
        var stored = await UploadTextAsync(Owner, "@my", $"autotest-allowed-{Suffix()}.txt", text);

        var attached = await AttachByIdAsync(stored.Id, stored.Title);

        attached.Status.Should().Be(200, attached.Error);
        attached.Data!.Content.Should().Be(text);
    }

    /// <summary>The smallest WordprocessingML package a reader accepts: one paragraph holding <paramref name="text"/>.</summary>
    private static byte[] CreateDocx(string text) => CreateZip(
        ("[Content_Types].xml",
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>"""),
        ("_rels/.rels",
            """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>"""),
        ("word/document.xml",
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:body></w:document>"""));
}
