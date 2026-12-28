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

public class KnowledgeWebsitePageTests
{
    private const string Url = "https://example.com/pricing";
    private const long NoLimit = long.MaxValue;

    [Fact]
    public void DemandAiEnabled_AiIsOff_IsRefused()
    {
        var demand = () => KnowledgeWebsiteVectorizationTask.DemandAiEnabled(new TenantAiAccessSettings { Enabled = false });

        demand.Should().Throw<System.Security.SecurityException>();
    }

    [Fact]
    public void DemandAiEnabled_AiIsOn_IsNotRefused()
    {
        var demand = () => KnowledgeWebsiteVectorizationTask.DemandAiEnabled(new TenantAiAccessSettings { Enabled = true });

        demand.Should().NotThrow();
    }

    [Fact]
    public void GetSource_IsTheKnowledgeBaseOfTheRoom()
    {
        var room = new Folder<int>(null) { Id = 1042, Title = "Handbook", FolderType = FolderType.KnowledgeRoom };

        KnowledgeWebsiteVectorizationTask.GetSource(room).Should().Be(new WebCrawlSource("1042", "KnowledgeBase", "Handbook"));
    }

    public static TheoryData<WebCrawlResult, string> Refusals => new()
    {
        { new WebCrawlResult.NotConfigured(), "NotConfigured" },
        { new WebCrawlResult.Forbidden(), "Forbidden" },
        { new WebCrawlResult.Invalid(), "Invalid" },
        { new WebCrawlResult.ProviderFailed("429", "rate limited"), "ProviderFailed 429 rate limited" }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void From_CrawlWithoutPages_IsNotRead(WebCrawlResult crawl, string outcome)
    {
        ASC.AI.Core.Vectorization.KnowledgeWebsitePage.From(crawl, Url, NoLimit).Should().Be(new ASC.AI.Core.Vectorization.KnowledgeWebsitePage.NotRead(outcome));
    }

    [Fact]
    public void From_UnavailableService_IsNotReadWithItsException()
    {
        var failure = new HttpRequestException("connection refused");

        ASC.AI.Core.Vectorization.KnowledgeWebsitePage.From(new WebCrawlResult.Unavailable("no answer", failure), Url, NoLimit)
            .Should().Be(new ASC.AI.Core.Vectorization.KnowledgeWebsitePage.NotRead("Unavailable no answer", failure));
    }

    [Fact]
    public void From_NoPages_IsWithoutText()
    {
        ASC.AI.Core.Vectorization.KnowledgeWebsitePage.From(new WebCrawlResult.Ok([]), Url, NoLimit).Should().Be(new ASC.AI.Core.Vectorization.KnowledgeWebsitePage.WithoutText());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void From_BlankText_IsWithoutText(string? text)
    {
        From(NoLimit, Page("Pricing", text), Page("Contacts", text)).Should().Be(new ASC.AI.Core.Vectorization.KnowledgeWebsitePage.WithoutText());
    }

    [Fact]
    public void From_SeveralPages_JoinsTheTextsThatAreNotBlank()
    {
        From(NoLimit, Page(null, "one"), Page(null, " "), Page(null, null), Page(null, "two"))
            .Should().BeOfType<ASC.AI.Core.Vectorization.KnowledgeWebsitePage.Readable>().Which.Text.Should().Be("one\n\ntwo");
    }

    [Theory]
    [InlineData("abcdef")]
    [InlineData("\u20ac\u20ac")]
    public void From_TextOfTheLimitInBytes_IsReadable(string sixBytes)
    {
        From(6, Page(null, sixBytes)).Should().BeOfType<ASC.AI.Core.Vectorization.KnowledgeWebsitePage.Readable>().Which.Text.Should().Be(sixBytes);
    }

    [Theory]
    [InlineData("abcdefg")]
    [InlineData("\u20ac\u20aca")]
    public void From_TextOneByteAboveTheLimit_IsTooLong(string sevenBytes)
    {
        From(6, Page(null, sevenBytes)).Should().Be(new ASC.AI.Core.Vectorization.KnowledgeWebsitePage.TooLong(7));
    }

    [Fact]
    public void From_TheSeparatorOfThePages_CountsTowardsTheLimit()
    {
        From(7, Page(null, "abc"), Page(null, "def")).Should().Be(new ASC.AI.Core.Vectorization.KnowledgeWebsitePage.TooLong(8));
        From(8, Page(null, "abc"), Page(null, "def")).Should().BeOfType<ASC.AI.Core.Vectorization.KnowledgeWebsitePage.Readable>();
    }

    [Fact]
    public void From_SeveralTitles_TakesTheFirstThatIsNotBlankNormalized()
    {
        From(NoLimit, Page(null, "text"), Page(" ", "text"), Page("\n Pricing ", "text"), Page("Contacts", "text"))
            .Should().BeOfType<ASC.AI.Core.Vectorization.KnowledgeWebsitePage.Readable>()
            .Which.Should().Match<ASC.AI.Core.Vectorization.KnowledgeWebsitePage.Readable>(page => page.Title == "Pricing" && page.ChunkTitle == "Pricing");
    }

    [Fact]
    public void From_NoTitle_NamesTheChunksByTheAddress()
    {
        From(NoLimit, Page(null, "text"), Page(" ", "text"))
            .Should().BeOfType<ASC.AI.Core.Vectorization.KnowledgeWebsitePage.Readable>()
            .Which.Should().Match<ASC.AI.Core.Vectorization.KnowledgeWebsitePage.Readable>(page => page.Title == null && page.ChunkTitle == Url);
    }

    private static ASC.AI.Core.Vectorization.KnowledgeWebsitePage From(long maxContentLength, params WebPage[] pages)
    {
        return ASC.AI.Core.Vectorization.KnowledgeWebsitePage.From(new WebCrawlResult.Ok(pages), Url, maxContentLength);
    }

    private static WebPage Page(string? title, string? text)
    {
        return new WebPage(Url, title, text);
    }
}
