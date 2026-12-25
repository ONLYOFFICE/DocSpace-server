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
/// The id of a third-party entry is no number: a query that casts files_tag_link.entry_id without a check works on MySQL,
/// which gives 0, and fails on PostgreSQL. The test reads the sources: each Convert.ToInt32(x.EntryId) (ToInt16 and
/// ToInt64 too) stands behind Regex.IsMatch of the same expression.
/// </summary>
public class EntryIdConversionGuardTests
{
    private const string Guard = "Regex.IsMatch(x.EntryId, \"^[0-9]+$\") ? Convert.ToInt32(x.EntryId) : -1";

    private static readonly System.Text.RegularExpressions.Regex _conversion =
        new(@"Convert\s*\.\s*ToInt(?:16|32|64)\(\s*(?<id>[\w.!?]*\bEntryId)\s*\)");

    [Fact]
    public void Sources_ConversionOfAnEntryId_IsGuarded()
    {
        var root = RepositoryRoot();
        var conversions = 0;
        var unguarded = new List<string>();

        foreach (var file in new[] { "common", "products", "web" }.SelectMany(folder => SourceFiles(Path.Combine(root, folder))))
        {
            var source = File.ReadAllText(file);
            conversions += _conversion.Count(source);
            unguarded.AddRange(Unguarded(source).Select(line => $"{Path.GetRelativePath(root, file)}:{line}"));
        }

        conversions.Should().BePositive("the scan has to find the conversions of the tag queries");
        unguarded.Should().BeEmpty("each needs the guard {0}", Guard);
    }

    [Theory]
    [InlineData("r => Regex.IsMatch(r.Link.EntryId, \"^[0-9]+$\") ? Convert.ToInt32(r.Link.EntryId) : -1", true)]
    [InlineData("r => Regex.IsMatch(r.Link.EntryId, \"^[0-9]+$\")\n    ? Convert.ToInt32(r.Link.EntryId)\n    : -1", true)]
    [InlineData("r => Convert.ToInt32(r.Link.EntryId)", false)]
    [InlineData("r => Convert.ToInt64(r.EntryId)", false)]
    [InlineData("r => Regex.IsMatch(r.Tag.EntryId, \"^[0-9]+$\") ? Convert.ToInt32(r.Link.EntryId) : -1", false)]
    public void Unguarded_Conversion_IsFoundUnlessItsOwnValueIsChecked(string source, bool guarded)
    {
        Unguarded(source).Any().Should().Be(!guarded);
    }

    private static IEnumerable<int> Unguarded(string source)
    {
        foreach (System.Text.RegularExpressions.Match match in _conversion.Matches(source))
        {
            var before = source[..match.Index].TrimEnd();
            if (!before.EndsWith('?') || !before[..^1].TrimEnd().EndsWith($"Regex.IsMatch({match.Groups["id"].Value}, \"^[0-9]+$\")", StringComparison.Ordinal))
            {
                yield return source.AsSpan(0, match.Index).Count('\n') + 1;
            }
        }
    }

    // without the test projects and the folders of builds and packages
    private static IEnumerable<string> SourceFiles(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*.cs"))
        {
            yield return file;
        }

        foreach (var child in Directory.EnumerateDirectories(folder))
        {
            var name = Path.GetFileName(child);
            if (name is "bin" or "obj" or "node_modules" or "Tests" || name.EndsWith(".Tests", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var file in SourceFiles(child))
            {
                yield return file;
            }
        }
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ASC.Tests.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"ASC.Tests.slnx not found above {AppContext.BaseDirectory}.");
    }
}
