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

namespace ASC.Api.Documentation;

/// <summary>
/// Puts the examples on the endpoint pages and the webhook trigger pages: a section with one tab
/// per language, in the place the page marked for it.
/// </summary>
/// <remarks>
/// The examples go onto the pages once they are cut rather than being written by the section
/// template, because both steps the section document goes through before that would break them:
/// <see cref="MdxSafe"/> escapes the `&lt;` that opens a tab, and <see cref="MarkdownSlicer"/>
/// promotes heading-like lines without telling code from prose, so a `### ` comment inside an
/// example would turn into a heading. Nothing reads a page after this.
/// <para>
/// Each tab reads its examples from a snippet file of its own, which holds the snippets of the
/// whole API between `&lt;!--snippet:original id--&gt;` markers and ends with `&lt;!--/snippets--&gt;`.
/// They are matched to the pages by the operation id the document states, the one name every
/// language shares: the methods the examples call are named differently in each of them, and so
/// is the id itself once a generator has recased it - the page is named by the Markdown
/// generator's id.
/// </para>
/// <para>
/// A webhook trigger page goes through <see cref="MdxSafe"/> too, and gets its examples the same
/// way, through <see cref="PlaceAsync"/>: they are filled in by <see cref="WebhookExamples"/>
/// rather than read from snippet files.
/// </para>
/// </remarks>
internal static class ExampleTabs
{
    /// <summary>
    /// Where a page wants its examples: a line of its own, directly above the heading the examples
    /// precede. The section template writes it on the endpoint pages, <see cref="WebhookMarkdown"/>
    /// on the trigger pages.
    /// </summary>
    internal const string ExampleMarker = "<!--example-->";

    private const string SnippetMarkerPrefix = "<!--snippet:";
    private const string SnippetsEndMarker = "<!--/snippets-->";
    private const string MarkerSuffix = "-->";
    private const string CodeFence = "```";

    /// <summary>
    /// Reads the snippets of one tab, keyed by the operation id the document states.
    /// </summary>
    /// <remarks>
    /// A marker with nothing under it is skipped, so the tab is left off that page rather than shown
    /// empty; none of the snippet templates writes one today. A file that stops before its end marker
    /// was cut short, and the snippet it stopped in could be cut short with it.
    /// </remarks>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> ReadSnippetsAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        var lines = await File.ReadAllLinesAsync(path, cancellationToken);
        var snippets = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        string? originalOperationId = null;
        var body = new List<string>();
        var ended = false;

        foreach (var line in lines)
        {
            if (line.StartsWith(SnippetMarkerPrefix, StringComparison.Ordinal)
                && line.EndsWith(MarkerSuffix, StringComparison.Ordinal))
            {
                Add(snippets, originalOperationId, body, path);

                originalOperationId = line[SnippetMarkerPrefix.Length..^MarkerSuffix.Length];
                body = [];
                continue;
            }

            if (line.StartsWith(SnippetsEndMarker, StringComparison.Ordinal))
            {
                Add(snippets, originalOperationId, body, path);

                ended = true;
                break;
            }

            if (originalOperationId != null)
            {
                body.Add(line);
            }
        }

        if (!ended)
        {
            throw new Exception($"{path} ends without {SnippetsEndMarker}");
        }

        return snippets;
    }

    /// <summary>
    /// Replaces the example marker on every page of a section: with the examples the tabs hold for
    /// that operation, or with nothing when none of them holds one. Returns how many pages got an
    /// example section.
    /// </summary>
    /// <remarks>
    /// The marker goes either way. Like the slicer's own markers, it is bookkeeping between the
    /// template and this tool and never reaches a published page.
    /// <para>
    /// The tabs hold the snippets of this section's operations only. That every snippet found a
    /// page is checked across the whole API once all sections are cut, by the command.
    /// </para>
    /// </remarks>
    public static async Task<int> ApplyAsync(
        IReadOnlyList<MarkdownSlicer.SlicedOperation> operations,
        string groupId,
        IReadOnlyList<TabSnippets> tabs,
        CancellationToken cancellationToken = default)
    {
        var exampled = 0;

        foreach (var operation in operations)
        {
            var examples = new List<TabExample>();

            foreach (var tab in tabs)
            {
                if (tab.Snippets.TryGetValue(operation.OriginalOperationId, out var snippet))
                {
                    examples.Add(new TabExample(tab.Tab, snippet));
                }
            }

            if (await PlaceAsync(operation.Path, operation.OperationId, groupId, examples, cancellationToken))
            {
                exampled++;
            }
        }

        return exampled;
    }

    /// <summary>
    /// Replaces the example marker on one page: with a section of <paramref name="examples"/>, in
    /// their order, or with nothing when there are none. Returns whether the page got a section.
    /// An example that is not one fenced code block fails the run (see <see cref="IsOneCodeBlock"/>).
    /// </summary>
    /// <param name="path">The page.</param>
    /// <param name="name">What the page documents, for the error when its marker is missing or doubled.</param>
    /// <param name="groupId">The group the tabs share across pages.</param>
    /// <param name="examples">The tabs of this page.</param>
    /// <param name="cancellationToken">The token to stop on.</param>
    public static async Task<bool> PlaceAsync(
        string path,
        string name,
        string groupId,
        IReadOnlyList<TabExample> examples,
        CancellationToken cancellationToken = default)
    {
        var lines = new List<string>(await File.ReadAllLinesAsync(path, cancellationToken));
        var marker = FindMarker(lines, name, path);

        foreach (var example in examples)
        {
            if (!IsOneCodeBlock(example.Lines))
            {
                throw new Exception(
                    $"The {example.Tab.Label} example of '{name}' is not one code block: it has to open with exactly {CodeFence} and a language, close with {CodeFence} alone, and hold no line that starts with {CodeFence} between them: {path}");
            }
        }

        lines.RemoveAt(marker);

        if (examples.Count > 0)
        {
            lines.InsertRange(marker, Section(groupId, examples));
        }

        await TextFile.WriteLinesAsync(path, lines, cancellationToken);

        return examples.Count > 0;
    }

    private static void Add(
        Dictionary<string, IReadOnlyList<string>> snippets,
        string? originalOperationId,
        List<string> body,
        string path)
    {
        if (originalOperationId == null)
        {
            return;
        }

        var snippet = MarkdownSlicer.Trim(body);

        if (snippet.Count == 0)
        {
            return;
        }

        if (!snippets.TryAdd(originalOperationId, snippet))
        {
            throw new Exception($"'{originalOperationId}' has two examples in {path}");
        }
    }

    /// <summary>
    /// Whether a snippet is a single fenced code block: an opening fence of three backticks with a
    /// language, a closing fence alone, and no line between them that starts with a fence. A longer
    /// opening fence is refused: the closing fence of three would not close it.
    /// </summary>
    /// <remarks>
    /// The snippet goes onto an MDX page as it is. A fence inside it would close the block early, and
    /// whatever follows - a value taken from the document, say - would be read as MDX, where a
    /// <c>&lt;</c> or a <c>{</c> starts a component or an expression and breaks the build of the site.
    /// </remarks>
    internal static bool IsOneCodeBlock(IReadOnlyList<string> snippet)
    {
        if (snippet.Count < 2
            || !snippet[0].StartsWith(CodeFence, StringComparison.Ordinal)
            || snippet[0].Length == CodeFence.Length
            || snippet[0][CodeFence.Length] == CodeFence[0]
            || snippet[^1] != CodeFence)
        {
            return false;
        }

        for (var i = 1; i < snippet.Count - 1; i++)
        {
            if (snippet[i].TrimStart().StartsWith(CodeFence, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The marked line. Exactly one: without it the examples would silently stop being published,
    /// and with two of them they would be printed twice.
    /// </summary>
    private static int FindMarker(List<string> lines, string name, string path)
    {
        var index = lines.IndexOf(ExampleMarker);

        if (index < 0 || lines.LastIndexOf(ExampleMarker) != index)
        {
            throw new Exception(
                $"The page of '{name}' does not carry exactly one {ExampleMarker}: {path}");
        }

        return index;
    }

    /// <summary>
    /// The example section put where the marker was. It ends on a blank line, because the marker
    /// stands directly above the next heading.
    /// </summary>
    /// <remarks>
    /// The imports stay with the tabs rather than heading the page: MDX takes an import anywhere at
    /// the top level, and the Markdown twin of the page, which is what agents read, then still opens
    /// with the endpoint's own heading. Each tag stands on a line of its own and the code is fenced
    /// off by blank lines, which is what makes MDX read the code inside a tab as Markdown.
    /// </remarks>
    private static IEnumerable<string> Section(string groupId, IReadOnlyList<TabExample> examples)
    {
        yield return "## Example";
        yield return string.Empty;
        yield return "import Tabs from '@theme/Tabs';";
        yield return "import TabItem from '@theme/TabItem';";
        yield return string.Empty;
        yield return $"<Tabs groupId=\"{groupId}\" queryString>";

        foreach (var example in examples)
        {
            yield return $"<TabItem value=\"{example.Tab.Value}\" label=\"{example.Tab.Label}\">";
            yield return string.Empty;

            foreach (var line in example.Lines)
            {
                yield return line;
            }

            yield return string.Empty;
            yield return "</TabItem>";
        }

        yield return "</Tabs>";
        yield return string.Empty;
    }

    /// <summary>
    /// One tab: <paramref name="Value"/> names it in the page URL and names the snippet file it is
    /// read from, <paramref name="Label"/> is what the reader is shown.
    /// </summary>
    internal sealed record Tab(string Value, string Label);

    /// <summary>
    /// The snippets one tab holds for a section, keyed by the operation id the document states.
    /// </summary>
    internal sealed record TabSnippets(Tab Tab, IReadOnlyDictionary<string, IReadOnlyList<string>> Snippets);

    /// <summary>
    /// What one tab shows on one page: the lines of its example, code fence included.
    /// </summary>
    internal sealed record TabExample(Tab Tab, IReadOnlyList<string> Lines);
}
