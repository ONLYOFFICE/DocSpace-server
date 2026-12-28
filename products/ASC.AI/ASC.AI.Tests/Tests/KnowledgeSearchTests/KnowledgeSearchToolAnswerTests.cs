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

namespace ASC.AI.Tests.Tests.KnowledgeSearchTests;

[Trait("Category", "AI")]
[Trait("Feature", "AI/KnowledgeSearch")]
public class KnowledgeSearchToolAnswerTests
{
    [Fact]
    public async Task ToolAnswer_FileHit_HasTheEditorLinkAndTheFileId()
    {
        var hit = await AnswerOfToolAsync(new KnowledgeSearchResult { Title = "Report", Text = "Text", Url = "/doceditor?fileId=61", FileId = 61 });

        hit.GetProperty("url").GetString().Should().Be("/doceditor?fileId=61");
        hit.GetProperty("fileId").GetInt32().Should().Be(61);
    }

    [Fact]
    public async Task ToolAnswer_PageHit_HasTheAddressAndNoFileIdField()
    {
        var hit = await AnswerOfToolAsync(new KnowledgeSearchResult { Title = "Page", Text = "Text", Url = "https://example.com/page" });

        hit.GetProperty("url").GetString().Should().Be("https://example.com/page");
        hit.TryGetProperty("fileId", out _).Should().BeFalse();
    }

    private static async Task<JsonElement> AnswerOfToolAsync(KnowledgeSearchResult result)
    {
        var function = AIFunctionFactory.Create(
            () => Task.FromResult(new List<KnowledgeSearchResult> { result }),
            new AIFunctionFactoryOptions { Name = "onlyoffice_knowledge_search", Description = "Knowledge search" });

        var answer = await function.InvokeAsync(new AIFunctionArguments(), TestContext.Current.CancellationToken);

        return answer.Should().BeOfType<JsonElement>().Subject.EnumerateArray().Single();
    }
}
