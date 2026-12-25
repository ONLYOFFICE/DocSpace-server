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
/// The ASC.AnyDoc package, which carries a native library per runtime, reaches a project only through
/// ASC.Files.TextExtraction: the dependency file of a project that references ASC.Files.Core without it does not list
/// the package, the one of AI.Worker does.
/// </summary>
public sealed class TextExtractionPackagingTests
{
    private const string AnyDocPackage = "ASC.AnyDoc/";

    [Theory]
    [InlineData("ASC.Files")]
    [InlineData("ASC.People")]
    [InlineData("ASC.Webhooks.Contract")]
    public void ProjectWithoutTextExtraction_DoesNotCarryTheAnyDocPackage(string project)
    {
        var packages = Packages(project);

        packages.Should().Contain(name => name.StartsWith("ASC.Files.Core/", StringComparison.Ordinal));
        packages.Should().NotContain(name => name.StartsWith(AnyDocPackage, StringComparison.Ordinal));
    }

    [Fact]
    public void AiWorker_CarriesTheAnyDocPackage()
    {
        Packages("ASC.AI.Worker").Should().Contain(name => name.StartsWith(AnyDocPackage, StringComparison.Ordinal));
    }

    private static List<string> Packages(string project)
    {
        using var dependencies = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, $"{project}.deps.json")));

        return dependencies.RootElement.GetProperty("libraries").EnumerateObject().Select(library => library.Name).ToList();
    }
}
