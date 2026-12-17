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
/// The table of the extensions each format converts to (<c>FileUtilityConfiguration.BuildExtsConvertible</c>), which
/// the configuration fills once and every request reads: the spelling of its keys and values, a format listed more
/// than once, an empty output and a format with no output.
/// </summary>
public class FileUtilityExtsConvertibleTests
{
    [Fact]
    public void BuildExtsConvertible_FormatWithOutputs_ListsThemUnderItsLowerCaseExtension()
    {
        var table = FileUtilityConfiguration.BuildExtsConvertible(
        [
            new FileFormatConfig { Name = "DOCX", Convert = ["pdf", ".odt"] },
            new FileFormatConfig { Name = ".xlsx", Convert = ["csv"] }
        ]);

        table.Keys.Should().BeEquivalentTo(".docx", ".xlsx");
        table[".docx"].Should().Equal(".pdf", ".odt");
        table[".xlsx"].Should().Equal(".csv");
    }

    [Fact]
    public void BuildExtsConvertible_FormatListedTwice_JoinsItsOutputsInTheOrderListed()
    {
        var table = FileUtilityConfiguration.BuildExtsConvertible(
        [
            new FileFormatConfig { Name = "docx", Convert = ["pdf"] },
            new FileFormatConfig { Name = "txt", Convert = ["docx"] },
            new FileFormatConfig { Name = "Docx", Convert = ["odt"] }
        ]);

        table.Keys.Should().BeEquivalentTo(".docx", ".txt");
        table[".docx"].Should().Equal(".pdf", ".odt");
    }

    [Fact]
    public void BuildExtsConvertible_EmptyOutput_IsLeftOut()
    {
        var table = FileUtilityConfiguration.BuildExtsConvertible(
        [
            new FileFormatConfig { Name = "docx", Convert = ["", "pdf", null] }
        ]);

        table[".docx"].Should().Equal(".pdf");
    }

    [Fact]
    public void BuildExtsConvertible_FormatWithNoOutput_HasNoEntry()
    {
        var table = FileUtilityConfiguration.BuildExtsConvertible(
        [
            new FileFormatConfig { Name = "png" },
            new FileFormatConfig { Name = "jpg", Convert = [""] },
            new FileFormatConfig { Name = "docx", Convert = ["pdf"] }
        ]);

        table.Keys.Should().BeEquivalentTo(".docx");
    }

    [Fact]
    public void Constructor_FileFormatsSection_FillsTheTableOfTheConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FileFormats:0:name"] = "docx",
                ["FileFormats:0:convert:0"] = "pdf",
                ["FileFormats:0:convert:1"] = "odt",
                ["FileFormats:1:name"] = "png"
            })
            .Build();

        var table = new FileUtilityConfiguration(configuration).ExtsConvertible;

        table.Keys.Should().BeEquivalentTo(".docx");
        table[".docx"].Should().Equal(".pdf", ".odt");
    }
}
