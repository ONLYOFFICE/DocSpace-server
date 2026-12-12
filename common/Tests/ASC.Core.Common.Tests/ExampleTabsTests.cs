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
/// How ExampleTabs of ASC.Api.Documentation reads the snippet file of a tab and which snippets it takes as one code
/// block: what it lets through goes onto an MDX page as it is.
/// </summary>
public sealed class ExampleTabsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"snippets-{Guid.NewGuid():N}.md");

    public void Dispose()
    {
        File.Delete(_path);
    }

    [Fact]
    public void IsOneCodeBlock_FenceWithLanguageAndClosingFence_IsOneBlock()
    {
        ExampleTabs.IsOneCodeBlock(["```go", "x := 1", "```"]).Should().BeTrue();
    }

    [Theory]
    [InlineData("```", "x := 1", "```")]
    [InlineData("````go", "x := 1", "```")]
    [InlineData("```go", "x := 1", "``` ")]
    [InlineData("```go", "  ```", "```")]
    [InlineData("go", "x := 1", "```")]
    public void IsOneCodeBlock_SnippetThatIsNotOneBlock_IsRefused(string first, string middle, string last)
    {
        ExampleTabs.IsOneCodeBlock([first, middle, last]).Should().BeFalse();
    }

    [Fact]
    public void IsOneCodeBlock_FenceAlone_IsRefused()
    {
        ExampleTabs.IsOneCodeBlock(["```go"]).Should().BeFalse();
    }

    [Fact]
    public async Task ReadSnippetsAsync_TwoSnippets_KeyedByTheirOperationIds()
    {
        await File.WriteAllLinesAsync(_path,
        [
            "text before the first marker",
            "<!--snippet:getFile-->",
            "```go",
            "a",
            "```",
            "",
            "<!--snippet:deleteFile-->",
            "```go",
            "b",
            "```",
            "<!--/snippets-->"
        ], TestContext.Current.CancellationToken);

        var snippets = await ExampleTabs.ReadSnippetsAsync(_path, TestContext.Current.CancellationToken);

        snippets.Keys.Should().BeEquivalentTo("getFile", "deleteFile");
        snippets["getFile"].Should().Equal("```go", "a", "```");
        snippets["deleteFile"].Should().Equal("```go", "b", "```");
    }

    [Fact]
    public async Task ReadSnippetsAsync_MarkerWithNothingUnderIt_IsSkipped()
    {
        await File.WriteAllLinesAsync(_path, ["<!--snippet:getFile-->", "", "<!--snippet:deleteFile-->", "```go", "b", "```", "<!--/snippets-->"], TestContext.Current.CancellationToken);

        var snippets = await ExampleTabs.ReadSnippetsAsync(_path, TestContext.Current.CancellationToken);

        snippets.Keys.Should().Equal("deleteFile");
    }

    [Fact]
    public async Task ReadSnippetsAsync_FileWithoutItsEndMarker_Throws()
    {
        await File.WriteAllLinesAsync(_path, ["<!--snippet:getFile-->", "```go", "a", "```"], TestContext.Current.CancellationToken);

        var read = () => ExampleTabs.ReadSnippetsAsync(_path, TestContext.Current.CancellationToken);

        await read.Should().ThrowAsync<Exception>().WithMessage("*ends without <!--/snippets-->");
    }

    [Fact]
    public async Task ReadSnippetsAsync_OperationWithTwoSnippets_Throws()
    {
        await File.WriteAllLinesAsync(_path,
            ["<!--snippet:getFile-->", "```go", "a", "```", "<!--snippet:getFile-->", "```go", "b", "```", "<!--/snippets-->"], TestContext.Current.CancellationToken);

        var read = () => ExampleTabs.ReadSnippetsAsync(_path, TestContext.Current.CancellationToken);

        await read.Should().ThrowAsync<Exception>().WithMessage("'getFile' has two examples*");
    }
}
