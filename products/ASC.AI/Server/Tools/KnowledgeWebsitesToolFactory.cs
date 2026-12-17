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

namespace ASC.AI.Tools;

[Scope(typeof(IAiToolFactory))]
public class KnowledgeWebsitesToolFactory(
    KnowledgeRoundRooms knowledgeRoundRooms,
    AiProjectRoomDao aiProjectRoomDao,
    TenantManager tenantManager) : IAiToolFactory
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    private const string Name = "onlyoffice_knowledge_websites";
    private const string CrawlingToolName = "web_crawling";

    private const string Description =
        "List the addresses of the websites of one knowledge base of this chat, newest first, one page at a time, with " +
        "the number of websites the knowledge base holds. Open the relevant addresses with the " + CrawlingToolName + " tool. " +
        "Use it for every question answered from the knowledge bases, together with the knowledge search: that search " +
        "covers documents only and never returns these websites.";

    private static readonly OrderBy _newestFirst = new(SortedByType.DateAndTime, false);

    public bool Owns(string toolName)
    {
        return toolName == Name;
    }

    public async Task<ToolBundle> BuildAsync(ResolvedToolContext context)
    {
        if (!context.WebCrawlingAvailable || context.FormSubAgent)
        {
            return ToolBundle.Empty;
        }

        var rooms = await knowledgeRoundRooms.GetAsync(context);
        if (rooms is not { Count: > 0 })
        {
            return ToolBundle.Empty;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var roomIds = rooms.Select(room => room.Id).ToList();
        var counts = await aiProjectRoomDao.GetKnowledgeWebsitesCountsAsync(tenantId, roomIds);

        if (counts.Count == 0)
        {
            return ToolBundle.Empty;
        }

        var roomsWithWebsites = rooms.Where(room => counts.ContainsKey(room.Id)).ToList();

        return new ToolBundle(Prompt(roomsWithWebsites, counts), [new AiTool(Name, MakeFunction(tenantId, roomIds))]);
    }

    private static string Prompt(List<Folder<int>> rooms, Dictionary<int, int> counts)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine("<knowledge_websites>");
        prompt.AppendLine("The knowledge bases of this chat hold two kinds of sources: documents and websites. The websites are not " +
                          "in the knowledge search index: no knowledge search result ever comes from them.");
        prompt.AppendLine("Websites:");

        foreach (var room in rooms)
        {
            var count = counts[room.Id];

            prompt.AppendLine($"- Knowledge base \"{TitleOf(room)}\" (id {room.Id.ToString(CultureInfo.InvariantCulture)}): " +
                              $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? "website" : "websites")}");
        }

        prompt.AppendLine("Rules:");
        prompt.AppendLine($"- For every question except greetings, thanks and questions about your capabilities, call the {Name} tool " +
                          "for each knowledge base above before answering, in the same step as the knowledge search when you search. " +
                          "Do not skip it because the search found something or because you cannot tell what the websites hold: " +
                          "the list is the only way to find out.");
        prompt.AppendLine($"- Open with the {CrawlingToolName} tool the addresses whose domain or path may relate to the question. " +
                          "When the addresses say nothing about their content, open up to 3 of them.");
        prompt.AppendLine("- Prefer these websites to a web search: they were added to the knowledge base on purpose.");
        prompt.AppendLine("- Cite each address you used as a Markdown link.");
        prompt.Append("</knowledge_websites>");

        return prompt.ToString();
    }

    private static string TitleOf(Folder<int> room)
    {
        return room.Title.ReplaceLineEndings(" ").Replace("\"", "'");
    }

    private AIFunction MakeFunction(int tenantId, List<int> roomIds)
    {
        return AIFunctionFactory.Create(Function, new AIFunctionFactoryOptions
        {
            Name = Name,
            Description = Description
        });

        async Task<KnowledgeWebsitesPage> Function(
            [Description("Id of the knowledge base, as the instructions name it")] int roomId,
            [Description("How many of the newest addresses to skip; 0 when omitted")] int? offset = null,
            [Description("How many addresses to return, from 1 to 50; 20 when omitted")] int? limit = null)
        {
            if (!roomIds.Contains(roomId))
            {
                throw new ArgumentException($"{roomId.ToString(CultureInfo.InvariantCulture)} is not the id of a knowledge base of this chat", nameof(roomId));
            }

            var start = Math.Max(0, offset ?? 0);
            var count = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);

            var websites = await aiProjectRoomDao.GetKnowledgeWebsitesAsync(tenantId, roomId, null, null, false, _newestFirst, start, count);
            var total = await aiProjectRoomDao.GetKnowledgeWebsitesTotalAsync(tenantId, roomId, null, null, false);

            return new KnowledgeWebsitesPage(roomId, total, start, [.. websites.Select(website => website.Url)]);
        }
    }
}

public record KnowledgeWebsitesPage(int RoomId, int Total, int Offset, List<string> Urls);
