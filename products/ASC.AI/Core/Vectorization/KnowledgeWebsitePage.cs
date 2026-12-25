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

namespace ASC.AI.Core.Vectorization;

public abstract record KnowledgeWebsitePage
{
    private const string PagesSeparator = "\n\n";

    private KnowledgeWebsitePage()
    {
    }

    public sealed record Readable(string Text, string? Title, string ChunkTitle) : KnowledgeWebsitePage;

    public sealed record NotRead(string Outcome, Exception? Exception = null) : KnowledgeWebsitePage;

    public sealed record WithoutText : KnowledgeWebsitePage;

    public sealed record TooLong(int Length) : KnowledgeWebsitePage;

    public static KnowledgeWebsitePage From(WebCrawlResult crawl, string url, long maxContentLength)
    {
        if (crawl is not WebCrawlResult.Ok ok)
        {
            return new NotRead(Describe(crawl), (crawl as WebCrawlResult.Unavailable)?.Exception);
        }

        var text = string.Join(PagesSeparator, ok.Pages.Select(p => p.Text).Where(t => !string.IsNullOrWhiteSpace(t)));
        if (text.Length == 0)
        {
            return new WithoutText();
        }

        var length = Encoding.UTF8.GetByteCount(text);
        if (length > maxContentLength)
        {
            return new TooLong(length);
        }

        var title = KnowledgeWebsite.NormalizeTitle(ok.Pages.Select(p => p.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)));

        return new Readable(text, title, title ?? url);
    }

    private static string Describe(WebCrawlResult result)
    {
        return result switch
        {
            WebCrawlResult.ProviderFailed failed => $"{nameof(WebCrawlResult.ProviderFailed)} {failed.Error} {failed.Message}",
            WebCrawlResult.Unavailable unavailable => $"{nameof(WebCrawlResult.Unavailable)} {unavailable.Reason}",
            _ => result.GetType().Name
        };
    }
}
