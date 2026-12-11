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
/// What the portal changes in a document builder script before the build, and how many produced files it accepts. The
/// document builder runs a line that starts with builder.SaveFile as a command of its own, which takes quoted literals
/// only, so a name put together in the script or a call inside a loop failed the build with error -3.
/// </summary>
public class DocumentBuilderScriptRunnerTests
{
    [Theory]
    [InlineData("builder.SaveFile(\"docx\", name);", "builderJS.SaveFile(\"docx\", name);")]
    [InlineData("builder . SaveFile (\"pdf\", \"a.pdf\");", "builderJS . SaveFile (\"pdf\", \"a.pdf\");")]
    [InlineData("for (var i = 0; i < 3; i++) {\n  builder.SaveFile(\"pdf\", \"c_\" + i + \".pdf\");\n}", "for (var i = 0; i < 3; i++) {\n  builderJS.SaveFile(\"pdf\", \"c_\" + i + \".pdf\");\n}")]
    public void RouteSaveFileThroughScript_SaveFileOnTheBuilder_MovesToBuilderJs(string script, string expected)
    {
        DocumentBuilderScriptRunner.RouteSaveFileThroughScript(script).Should().Be(expected);
    }

    [Theory]
    [InlineData("builderJS.SaveFile(\"docx\", name);")]
    [InlineData("mybuilder.SaveFile(\"docx\", \"a.docx\");")]
    [InlineData("cfg.builder.SaveFile(\"docx\", \"a.docx\");")]
    [InlineData("$builder.SaveFile(\"docx\", \"a.docx\");")]
    [InlineData("builder.CreateFile(\"docx\");\nbuilder.OpenFile(\"https://host/a.docx\");\nbuilder.CloseFile();")]
    public void RouteSaveFileThroughScript_AnyOtherCall_IsLeftAlone(string script)
    {
        DocumentBuilderScriptRunner.RouteSaveFileThroughScript(script).Should().Be(script);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public void CheckProducedFiles_UpToTheLimit_IsAccepted(int count)
    {
        var check = () => DocumentBuilderScriptRunner.CheckProducedFiles(count);

        check.Should().NotThrow();
    }

    [Theory]
    [InlineData(0, "produced no file")]
    [InlineData(21, "saved 21 files, and at most 20 are allowed")]
    public void CheckProducedFiles_NoneOrOverTheLimit_IsRefused(int count, string message)
    {
        var check = () => DocumentBuilderScriptRunner.CheckProducedFiles(count);

        check.Should().Throw<ArgumentException>().Which.Message.Should().Contain(message);
    }
}
