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

namespace ASC.AnyDoc.Tests;

public sealed class CorpusTests
{
    private const string Docx = "Text editors";
    private const string Xlsx = "SALES REPORT";
    private const string Pptx = "Presentation Editor";
    private const string Ppt = "Test Presentation";
    private const string Pdf = "Willingness to relocate";

    public static TheoryData<string, string, string> Samples => new()
    {
        { "sample.docx", "docx", Docx },
        { "sample.docm", "docm", Docx },
        { "sample.dotx", "dotx", Docx },
        { "sample.dotm", "dotm", Docx },
        { "sample.xlsx", "xlsx", Xlsx },
        { "sample.xlsm", "xlsm", Xlsx },
        { "sample.xltx", "xltx", Xlsx },
        { "sample.xltm", "xltm", Xlsx },
        { "sample.xlam", "xlam", Xlsx },
        { "sample.ppt", "ppt", Ppt },
        { "sample.ppt", "pps", Ppt },
        { "sample.ppt", "pot", Ppt },
        { "sample.pptx", "pptx", Pptx },
        { "sample.pptm", "pptm", Pptx },
        { "sample.ppsx", "ppsx", Pptx },
        { "sample.ppsm", "ppsm", Pptx },
        { "sample.pdf", "pdf", Pdf },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void Convert_SupportedFormat_ReturnsItsText(string file, string extension, string text)
    {
        var markdown = Documents.Convert(Documents.Sample(file), extension, TestContext.Current.CancellationToken);

        markdown.Should().Contain(text);
    }

    [Fact]
    public void Convert_ExtensionWithDot_ReturnsTheText()
    {
        var markdown = Documents.Convert(Documents.Sample("sample.docx"), ".docx", TestContext.Current.CancellationToken);

        markdown.Should().Contain(Docx);
    }

    [Theory]
    [InlineData("blank.docx", "docx")]
    [InlineData("blank.pdf", "pdf")]
    public void Convert_BlankDocument_ReturnsNoText(string file, string extension)
    {
        var markdown = Documents.Convert(Documents.Sample(file), extension, TestContext.Current.CancellationToken);

        markdown.Trim().Should().BeEmpty();
    }

    [Theory]
    [InlineData("damaged.docx", "docx", AnyDocErrorCode.Malformed)]
    [InlineData("damaged.pdf", "pdf", AnyDocErrorCode.Malformed)]
    [InlineData("encrypted.docx", "docx", AnyDocErrorCode.Encrypted)]
    public void Convert_UnreadableDocument_ThrowsItsCodeWithAMessage(string file, string extension, AnyDocErrorCode code)
    {
        var convert = () => Documents.Convert(Documents.Sample(file), extension, TestContext.Current.CancellationToken);

        convert.Should().Throw<AnyDocException>()
            .Where(exception => exception.Code == code && exception.Message.Length > $"anydoc failed with {code}".Length);
    }

    [Fact]
    public void Convert_UnknownBytesUnderAnUnknownExtension_ThrowsUnsupported()
    {
        var convert = () => Documents.Convert(Encoding.ASCII.GetBytes("not a document"), "bin", TestContext.Current.CancellationToken);

        convert.Should().Throw<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.Unsupported);
    }
}
