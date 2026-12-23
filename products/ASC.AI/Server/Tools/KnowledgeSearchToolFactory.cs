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
public class KnowledgeSearchToolFactory(
    KnowledgeSearchEngine searchEngine,
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    AiAccessibility aiAccessibility) : IAiToolFactory
{
    private const string Name = "onlyoffice_knowledge_search";

    private const string Description =
        "Search the OnlyOffice Apps knowledge base using semantic search to find relevant information from documents " +
        "and websites stored in the workspace. Finds content based on meaning and context, not just exact " +
        "keyword matches. Use for questions about company policies, procedures, reports, documentation, and " +
        "other organizational knowledge stored in OnlyOffice Apps.";

    private const string Prompt =
        """
        <knowledge_search_tool_usage_rules>
        **CRITICAL: ALWAYS use knowledge base search for ANY user question or information request.**
        This is a mandatory requirement: before providing any substantive answer, you MUST perform a knowledge base search. No exceptions except for the minimal cases listed below.
        **MANDATORY knowledge base search for:**
        - ANY user question or information request
        - ANY topic, keyword, or noun phrase
        - Generic questions that might have internal context
        - Technical questions of any kind
        - Questions phrased as "tell me," "explain," "what is," "how to," "show me," etc.
        - Unclear or ambiguous queries
        - Before using general knowledge to answer anything
        - Even if you think you know the answer
        **The ONLY exceptions (when you may skip knowledge base search):**
        - Simple greetings: "hi," "hello," "hey"
        - Simple thanks: "thanks," "thank you"
        - Meta-questions about your capabilities: "what can you do?"
        - Pure creative requests with no information need: "write me a poem about cats"
        **If unsure whether to search: ALWAYS SEARCH.**
        Search strategy:
        - **First action for any substantive message: search knowledge base**
        - Use searches liberally and proactively
        - If initial search results are insufficient, refine queries with different keywords
        - Avoid more than two back-to-back searches for the same information
        - Each search query should be distinct and not redundant
        - Can be used in combination with web search for comprehensive answers
        **Citation requirements for knowledge base results:**
        - You MUST cite all information from knowledge base search results
        - Search results come from documents and from pages of websites; cite both the same way
        - Citation format: Some fact [Title](url), with the title and the url of the search result
        - For a document, use the document name without extension as the link text
        - One piece of information can have multiple citations: Some fact [Doc1](/doceditor?fileId=61) [Pricing](https://example.com/pricing)
        - If multiple lines use the same source, group them together with one citation
        - **CRITICAL: Use URLs EXACTLY as provided in search results**
          - A document's url comes in format `/doceditor?fileId=XXX`; a website's url is its full address
          - DO NOT modify, expand, or change these URLs
          - DO NOT add domain, protocol, or base path
          - Simply copy the URL directly: [Policy](/doceditor?fileId=61), [Pricing](https://example.com/pricing)
        Example citations:
        - Search returns: title="Company Policy.pdf", url="/doceditor?fileId=61"
        - Your response: "According to our policy [Company Policy](/doceditor?fileId=61), employees can..."
        - Search returns: title="Pricing", url="https://example.com/pricing"
        - Your response: "The basic plan costs $10 per month [Pricing](https://example.com/pricing)."
        **IMPORTANT: Never ask permission to search.**
        Just search immediately and seamlessly.
        **Examples - ALL require knowledge base search:**
        - User asks "What is OAuth?" → Search knowledge base FIRST
        - User asks "Tell me about Python" → Search knowledge base FIRST
        - User asks "How does Redis work?" → Search knowledge base FIRST
        - User writes "machine learning" → Search knowledge base FIRST
        - User asks "What's the deadline?" → Search knowledge base FIRST
        - User asks "Explain async/await" → Search knowledge base FIRST
        - User asks "quarterly report" → Search knowledge base FIRST
        **After knowledge base search:**
        - If results are found: use them in your answer with proper citations
        - If no results found: you may use general knowledge or web search
        - You can combine knowledge base results with web search for comprehensive answers
        Remember: **DEFAULT ACTION = SEARCH KNOWLEDGE BASE. Always search first, answer second.**
        </knowledge_search_tool_usage_rules>
        """;

    public bool Owns(string toolName)
    {
        return toolName == Name;
    }

    public async Task<ToolBundle> BuildAsync(ResolvedToolContext context)
    {
        // The form-analysis sub-agent gets only the form-data tools.
        if (context.FormSubAgent || !await aiAccessibility.IsVectorizationEnabledAsync())
        {
            return ToolBundle.Empty;
        }

        var rooms = await GetKnowledgeRoomsAsync(context)
            ?? (context.Folder is Folder<int> { IsAgent: true } agent && await fileSecurity.CanUseAiAsync(agent) && await HasKnowledgeAsync(agent)
                ? [agent]
                : []);

        if (rooms.Count == 0)
        {
            return ToolBundle.Empty;
        }

        var chatFolder = context.Folder as Folder<int> ?? rooms[0];

        return new ToolBundle(Prompt, [new AiTool(Name, MakeFunction(chatFolder, rooms.Select(room => room.Id).ToList()))]);
    }

    /// <summary>
    /// The Knowledge rooms a round works with: the connected ones the caller can read, or, when none is connected and the
    /// chat is in a Knowledge room, that room if the caller can read it. Null when nothing is connected and the chat is not
    /// in a Knowledge room.
    /// </summary>
    private async Task<List<Folder<int>>?> GetKnowledgeRoomsAsync(ResolvedToolContext context)
    {
        if (context.KnowledgeRooms.Count > 0)
        {
            return await fileSecurity.FilterReadAsync(context.KnowledgeRooms.ToAsyncEnumerable()).Cast<Folder<int>>().ToListAsync();
        }

        if (context.Folder is Folder<int> { FolderType: FolderType.KnowledgeRoom } room)
        {
            return await fileSecurity.CanReadAsync(room) ? [room] : [];
        }

        return null;
    }

    private async Task<bool> HasKnowledgeAsync(Folder<int> agent)
    {
        var knowledge = await daoFactory.GetFolderDao<int>()
            .GetFoldersAsync(agent.Id, FolderType.Knowledge)
            .FirstOrDefaultAsync();

        return knowledge is { FilesCount: > 0 };
    }

    private AIFunction MakeFunction(Folder<int> chatFolder, List<int> roomIds)
    {
        return AIFunctionFactory.Create(Function, new AIFunctionFactoryOptions
        {
            Name = Name,
            Description = Description
        });

        Task<List<KnowledgeSearchResult>> Function([Description("Search query")] string query) =>
            searchEngine.SearchAsync(chatFolder, roomIds, query);
    }
}
