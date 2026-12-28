// What each adapter extracts, how it tags the blocks and which tokens go into ⟦ ⟧.

import { test } from "node:test";
import assert from "node:assert/strict";
import { join } from "node:path";
import { writeFileSync } from "node:fs";
import { fixture, judgeView, read, run, tmp } from "./helpers.mjs";
import { fromSource } from "../lib/load.mjs";
import { protectInline, decodeEntities } from "../adapters/inline.mjs";
import { detectFormat } from "../adapters/index.mjs";

const texts = (blocks) => blocks.map((b) => b.text).join("\n");

test("markdown: blocks and tags, front matter, comments, code and definitions skipped", async () => {
  const blocks = await judgeView("markdown", read(fixture("sample.md")));
  const all = texts(blocks);
  for (const hidden of ["front matter value", "HTML comment", "curl -X POST", "indented code", "[guide]:"]) {
    assert.ok(!all.includes(hidden), `${hidden} must not reach the judge`);
  }
  assert.deepEqual(blocks.map((b) => b.tag).slice(0, 4), ["heading", "p", "heading", "li"]);
  assert.ok(blocks.some((b) => b.tag === "cell" && b.text === "The quota is exceeded."));
  assert.ok(blocks.some((b) => b.tag === "blockquote" && b.text === "A quoted note that spans two lines."));
  assert.equal(blocks.find((b) => b.text.startsWith("The quota is 50%")).section, "limits");
});

test("markdown: ⟦ ⟧ around code spans, routes, paths, placeholders and normative words", async () => {
  const all = texts(await judgeView("markdown", read(fixture("sample.md"))));
  for (const token of ["⟦POST api/2.0/files/{folderId}/upload⟧", "⟦.claude/rules/caching.md⟧", "⟦C:\\Logs\\files.log⟧", "⟦{0}⟧", "⟦{{name}}⟧", "⟦<name>⟧", "⟦$DOCSPACE_HOME⟧", "⟦MUST NOT⟧"]) {
    assert.ok(all.includes(token), `${token} expected in ${all}`);
  }
});

test("markdown: a link shows its text, its address is a hidden protected token", () => {
  const { blocks, tokens } = fromSource("See the [room settings](https://example.com/q) now.\n", "markdown");
  assert.equal(blocks[0].text, "See the room settings now.");
  assert.equal(tokens["LINK https://example.com/q"], 1);
});

test("markdown: a reference link keeps its label as a hidden token", () => {
  const { tokens } = fromSource("See [the guide][guide].\n\n[guide]: https://example.com/g\n", "markdown");
  assert.equal(tokens["LINK [guide]"], 1);
  assert.equal(tokens["LINK https://example.com/g"], 1);
});

test("markdown: a nested link does not restart the outer parse", () => {
  const { blocks } = fromSource("A [b](https://x.example) c `d` [e](https://y.example) f.\n", "markdown");
  assert.equal(blocks[0].text, "A b c ⟦d⟧ e f.");
});

test("markdown: a badge, an image inside a link, keeps both addresses as hidden tokens and shows no text", () => {
  const view = (source) => {
    const { blocks, tokens } = fromSource(source, "markdown");
    return [blocks.map((b) => b.text), Object.keys(tokens).sort()];
  };
  const both = ["LINK https://a.example/c.svg", "LINK https://a.example/go"];
  assert.deepEqual(view("[![Build](https://a.example/c.svg)](https://a.example/go) Text goes here.\n"), [["Text goes here."], both]);
  assert.deepEqual(view('[![Build](https://a.example/c.svg "The (last) build")](https://a.example/go "Go") Text.\n'), [["Text."], both]);
  assert.deepEqual(view("[![Build](https://a.example/c.svg) the build](https://a.example/go) is green.\n"), [["the build is green."], both]);
  assert.deepEqual(view("Text [![A](a.svg)](a) and [![B](b.svg)](b).\n"), [["Text and ."], ["LINK a", "LINK a.svg", "LINK b", "LINK b.svg"]]);
  assert.deepEqual(view("Text [![A][img]][go] and [![B](b.svg)][go].\n"), [["Text and ."], ["LINK [go]", "LINK [img]", "LINK b.svg"]]);
  // a paragraph of badges alone has no text for the judge, and its addresses are guarded all the same
  assert.deepEqual(view("[![Build](https://a.example/c.svg)](https://a.example/go)\n\n> ![B](b.svg)\n"), [[], ["LINK b.svg", ...both]]);
  assert.equal(fromSource("> ![B](b.svg)\n", "markdown").tokens["LINK b.svg"], 1);
  // an image in brackets that are no link stays an image, and a plain link keeps its text
  assert.deepEqual(view("Text [![A](a.svg) in brackets] and [b](b).\n"), [["Text [ in brackets] and b."], ["LINK a.svg", "LINK b"]]);
});

test("markdown: the stars of a path or a glob stay, emphasis markers go", () => {
  const text = (source) => fromSource(source + "\n", "markdown").blocks[0].text.replace(/[⟦⟧]/g, "");
  for (const glob of [
    "Read .claude/rules/** and products/**/x.cs before the work.",
    "Read .claude/rules/**, products/**, and common/**.",
    "Read products/**/x.cs and common/**/y.cs now.",
    "Read **/*.cs, **/*.ts and (**/*.md) or (**/*.py).",
    "Read products/*/Tests and common/*/Tests, web/*.cs and sdk/*.cs.",
    "Read *.cs and *.ts files.",
  ]) assert.equal(text(glob), glob);
  for (const [source, plain] of [
    ["A **bold** and *slanted* word, ***both***.", "A bold and slanted word, both."],
    ["Open **src/** and **src/**, then */tmp/x*.", "Open src/ and src/, then /tmp/x."],
    ["**/api/2.0/files** is a route.", "/api/2.0/files is a route."],
    ["**See `x/**` now**, and **[a](b/**) c**.", "See x/** now, and a c."],
    ["The **`rules/`** folder and **a/`b`/** too.", "The rules/ folder and a/b/ too."],
    ["**[link *in* it](x)** ends.", "link in it ends."],
  ]) assert.equal(text(source), plain);
  // a star written as an escape in a link's text stays there as well
  assert.equal(text("See [the rules/** folder](x) and [a \\*b\\*](y)."), "See the rules/** folder and a *b*.");
});

test("markdown: a wrapped line starting with '401.' continues the paragraph; '1.' starts a list", () => {
  const wrapped = fromSource("A caller without a link gets\n401. Pass the link instead.\n", "markdown");
  assert.deepEqual(wrapped.blocks.map((b) => b.text), ["A caller without a link gets 401. Pass the link instead."]);
  assert.equal(wrapped.tokens["# 401"], 1);
  const list = fromSource("Steps:\n1. Open the room.\n2. Save.\n", "markdown");
  assert.deepEqual(list.blocks.map((b) => b.sub), ["p", "li", "li"]);
  const doc = JSON.stringify({ openapi: "3.0.1", info: { title: "t", version: "1" }, paths: { "/a": { put: { description: "A caller gets\r\n401. Pass the link.", responses: {} } } } });
  const desc = fromSource(doc, "openapi").blocks.filter((b) => b.sub === "description").map((b) => b.text);
  assert.deepEqual(desc, ["A caller gets ⟦401⟧. Pass the link."]);
});

test("markdown: a wrapped line of a list item or a quote starting with '401.' continues it, unless it is the next item of a numbered list", () => {
  const view = (source) => fromSource(source, "markdown").blocks.map((b) => `${b.sub}: ${b.text}`);
  assert.deepEqual(view("- The call returns\n401. Nothing changes.\n- Two.\n"), ["li: The call returns 401. Nothing changes.", "li: Two."]);
  assert.deepEqual(view("- The call returns\n  401) Nothing changes.\n"), ["li: The call returns 401) Nothing changes."]);
  assert.deepEqual(view("- One.\n  - The call returns\n    401. Nothing changes.\n"), ["li: One.", "li: The call returns 401. Nothing changes."]);
  assert.deepEqual(view("1. The call returns\n   401. Nothing changes.\n2. Two.\n"), ["li: The call returns 401. Nothing changes.", "li: Two."]);
  assert.deepEqual(view("> The call returns\n> 401. Nothing changes.\n"), ["blockquote: The call returns 401. Nothing changes."]);
  assert.deepEqual(view("> - The call returns\n> 401. Nothing changes.\n"), ["li: The call returns 401. Nothing changes."]);
  // another delimiter is another list, which only 1 may start inside a paragraph
  assert.deepEqual(view("1. The call returns\n401) Nothing changes.\n"), ["li: The call returns 401) Nothing changes."]);
  // still items: the next one of a numbered list at any level, a list started by 1, any item after a blank line
  assert.deepEqual(view("1. One.\n2. Two.\n   1) In.\n   2) Next.\n3. Three.\n"), ["li: One.", "li: Two.", "li: In.", "li: Next.", "li: Three."]);
  assert.deepEqual(view("- One.\n  1. In.\n  2. Next.\n"), ["li: One.", "li: In.", "li: Next."]);
  assert.deepEqual(view("- One.\n\n5. Five.\n"), ["li: One.", "li: Five."]);
});

test("markdown: a backslash inside a code span or an autolink stays; outside it is an escape", () => {
  const text = (source) => fromSource(source, "markdown").blocks.map((b) => b.text).join("\n");
  assert.equal(text("Use `\\d+\\.txt` here.\n"), "Use ⟦\\d+\\.txt⟧ here.");
  assert.equal(text("Use ``a\\`b\\.c`` here.\n"), "Use ⟦a\\`b\\.c⟧ here.");
  assert.equal(text("Use `a\\` and b\\.\n"), "Use ⟦a\\⟧ and b.");
  assert.equal(text("Read [the `a\\.b` rule](https://x.example) first.\n"), "Read the ⟦a\\.b⟧ rule first.");
  assert.equal(text("Open <https://x.example/a\\_b> now.\n"), "Open ⟦https://x.example/a\\_b⟧ now.");
  assert.equal(text("A \\`plain\\` word, 5 \\* 3 and [a \\*b\\* c](https://x.example).\n"), "A `plain` word, 5 * 3 and a *b* c.");
  // a run of backticks closes only with a run of the same length
  assert.equal(text("Type ``` or `x` here.\n"), "Type ``` or ⟦x⟧ here.");
  // GFM takes the backslash off an escaped pipe of a table cell before it reads the code span
  assert.equal(text("| Code |\n|---|\n| `a\\|b\\.c` |\n"), "Code\n⟦a|b\\.c⟧");
});

test("markdown: code inside a list item never reaches the judge, indented from the item's text", async () => {
  const source = [
    "1. Build the server:",
    "",
    "       dotnet build ASC.Web.slnx --configuration Release",
    "",
    "2. Restart it:",
    "",
    "   ~~~",
    "   sudo systemctl restart docspace",
    "   ~~~",
    "",
    "- Then check the log.",
    "",
    "  The log is in the logs folder.",
    "",
  ].join("\n");
  const blocks = await judgeView("markdown", source);
  assert.deepEqual(blocks.map((b) => `${b.tag} ${b.text}`), [
    "li Build the server:",
    "li Restart it:",
    "li Then check the log.",
    "li The log is in the logs folder.",
  ]);
});

test("markdown: a list item's own paragraphs stay prose; its fences and tabs count from the item's text", async () => {
  const source = [
    "1.  Build the server first.",
    "",
    "    Then restart it and check the log.",
    "",
    "-   Second item.",
    "",
    "    A continuation paragraph.",
    "",
    "- Restart it:",
    "    ~~~",
    "    sudo systemctl restart docspace",
    "    ~~~",
    "- Build it:",
    "    ```",
    "    dotnet build",
    "    ```",
    "-\tTabbed item.",
    "",
    "\tTabbed continuation.",
    "",
    "\t\tdotnet test",
    "",
  ].join("\n");
  const blocks = await judgeView("markdown", source);
  assert.deepEqual(blocks.map((b) => `${b.tag} ${b.text}`), [
    "li Build the server first.",
    "li Then restart it and check the log.",
    "li Second item.",
    "li A continuation paragraph.",
    "li Restart it:",
    "li Build it:",
    "li Tabbed item.",
    "li Tabbed continuation.",
  ]);
});

test("markdown: indented code after a task item or after a list ended by another block never reaches the judge", async () => {
  const ended = (between) => ["- Install the package.", "", ...between, "", "    sudo systemctl restart docspace", ""].join("\n");
  const cases = {
    "task box": "- [ ] Restart the service:\n\n      sudo systemctl restart docspace\n\n- Plain item.\n",
    quote: ended(["> Run it as root."]),
    fence: ended(["```sh", "apt install docspace", "```"]),
    table: ended(["| Key | Value |", "| --- | --- |", "| a | b |"]),
    "HTML line": ended(["<div>"]),
    "thematic break": ended(["***"]),
    "reference definition": ended(["[guide]: https://example.com/g"]),
    "nested list, code under the outer item": "- Outer item.\n  - Inner item.\n\n  More of the outer item.\n\n      sudo systemctl restart docspace\n",
    "after a break, no blank line": "- Install.\n***\n    sudo systemctl restart docspace\n",
    // the same blocks straight after the item, with no blank line between: each ends the list (a definition does not: it is no
    // break in a paragraph)
    ...Object.fromEntries(
      [["heading", "# Setup"], ["quote", "> Run it as root."], ["fence", "```\napt install docspace\n```"], ["table", "| Key | Value |\n| --- | --- |"], ["HTML line", "<div>"], ["comment", "<!--\nnote\n-->"]]
        .map(([name, block]) => [`${name}, no blank line`, `- Install the package.\n${block}\n\n    sudo systemctl restart docspace\n`]),
    ),
    "after a heading, no blank line": "# Setup\n    sudo systemctl restart docspace\n",
  };
  for (const [name, source] of Object.entries(cases)) {
    const all = texts(await judgeView("markdown", source));
    assert.ok(!all.includes("systemctl"), `${name}: the code reached the judge: ${all}`);
  }
  // a paragraph after a fence inside an item belongs to the item, and so does the next one
  const fenced = await judgeView("markdown", "- Restart the service:\n  ```\n  sudo systemctl restart docspace\n  ```\n  Then check the log.\n\n    The log is in the logs folder.\n");
  assert.deepEqual(fenced.map((b) => `${b.tag} ${b.text}`), ["li Restart the service:", "li Then check the log.", "li The log is in the logs folder."]);
  // a task box is not part of the item's indent: four spaces after it are the item's own paragraph
  const task = await judgeView("markdown", "- [ ] Restart the service.\n\n  Then check the log.\n");
  assert.deepEqual(task.map((b) => `${b.tag} ${b.text}`), ["li Restart the service.", "li Then check the log."]);
});

test("markdown: a tab is 4 columns wide: a tab and a space after '- ' are the item's text, not code", async () => {
  // column 5 is less than the item's 2 + 4; a tab 5 columns wide would reach column 6, which is code
  const blocks = await judgeView("markdown", "- Item one.\n\n\t Then check the log.\n");
  assert.deepEqual(blocks.map((b) => `${b.tag} ${b.text}`), ["li Item one.", "li Then check the log."]);
});

test("markdown: code after a setext heading inside a list item, or five spaces after a marker, never reaches the judge", async () => {
  const cases = {
    "setext heading in an item": "- Setup\n\n  Restart\n  =======\n      sudo systemctl restart docspace\n",
    // the underline is indented from the item's text, not from the margin
    "setext heading in a nested item": "- Install DocSpace.\n  - Then restart it:\n    =====\n        sudo systemctl restart docspace\n",
    "setext heading in a '10.' item": "10. Restart the service\n\n    Restart\n    =======\n        sudo systemctl restart docspace\n",
    "setext heading after '-   '": "-   Setup\n\n    Restart\n    -------\n        sudo systemctl restart docspace\n",
    "setext heading on the item's line": "- Restart\n  -------\n      sudo systemctl restart docspace\n",
    "five spaces after a marker": "-     sudo systemctl restart docspace\n",
    "six spaces after a number": "1.      sudo systemctl restart docspace\n       sudo systemctl status docspace\n",
  };
  for (const [name, source] of Object.entries(cases)) {
    const all = texts(await judgeView("markdown", source));
    assert.ok(!all.includes("systemctl"), `${name}: the code reached the judge: ${all}`);
  }
  // the heading is a heading of the item, and four spaces after a marker are still the item's text
  const blocks = await judgeView("markdown", "- Setup\n\n  Restart\n  =======\n\n-    Check the log.\n");
  assert.deepEqual(blocks.map((b) => `${b.tag} ${b.text}`), ["li Setup", "heading Restart", "li Check the log."]);
  // an underline left of the item's text is not the item's: it continues the item's line as text
  const lazy = await judgeView("markdown", "- Setup\n =======\n");
  assert.deepEqual(lazy.map((b) => `${b.tag} ${b.text}`), ["li Setup ======="]);
  // after code that starts on the marker's line, a line indented less than 4 from the item's text is its text
  const after = await judgeView("markdown", "-     sudo systemctl restart docspace\n     Then check the log.\n");
  assert.deepEqual(after.map((b) => `${b.tag} ${b.text}`), ["li Then check the log."]);
  // a heading, a break and a definition in a nested item count from its text, as the underline does;
  // four spaces past the item's text are no longer any of them
  const nested = await judgeView("markdown", "- A\n  - B\n\n    ## Heading in order to see\n\n    ***\n    [ref]: https://example.com/x\n\n        ## Not a heading\n");
  assert.deepEqual(nested.map((b) => `${b.tag} ${b.text}`), ["li A", "li B", "heading Heading in order to see"]);
  // a tab that crosses the item's text column leaves the rest of its width: five columns past the text
  // continue the item's paragraph, they start no heading
  const tab = await judgeView("markdown", "- Item text\n\t   ## not a heading\n");
  assert.deepEqual(tab.map((b) => `${b.tag} ${b.text}`), ["li Item text ## not a heading"]);
  // the same lines from the margin, outside a list, are code from four spaces on
  const margin = await judgeView("markdown", "Text.\n\n   ## Heading\n\n    ## Code\n");
  assert.deepEqual(margin.map((b) => `${b.tag} ${b.text}`), ["p Text.", "heading Heading"]);
});

test("markdown: a quote holds Markdown of its own: its code, fences and list items with code never reach the judge", async () => {
  const source = "> Note the steps:\n>\n> -     sudo restart\n> ```\n> make all\n> ```\n>     sudo systemctl restart docspace\n> - Check the log.\n\n- An item\n\n    > Quoted in the item.\n\n        sudo systemctl status docspace\n";
  const blocks = await judgeView("markdown", source);
  assert.deepEqual(blocks.map((b) => `${b.tag} ${b.text}`), ["blockquote Note the steps:", "li Check the log.", "li An item", "blockquote Quoted in the item."]);
  // the blocks of a quote keep their own source lines, and a definition in it is guarded like one outside
  assert.deepEqual(fromSource(source, "markdown").blocks.map((b) => b.line), [1, 8, 10, 12]);
  assert.equal(fromSource("> See [the guide][g].\n>\n> [g]: https://example.com/guide\n", "markdown").tokens["LINK https://example.com/guide"], 1);
  // a heading in a quote starts no section, and does not count for the level the text is split on
  const sections = fromSource("# Title\n\n## A\n\nText A.\n\n> # Q one\n> In the quote.\n>\n> # Q two\n\n## B\n\nText B.\n", "markdown").blocks;
  assert.deepEqual(sections.map((b) => `${b.sub} ${b.section} ${b.top}`), ["h1 title title", "h2 a a", "p a a", "h1 a a", "blockquote a a", "h1 a a", "h2 b b", "p b b"]);
});

test("html: a block ends on the line of its last text, not on a comment or a closing tag after it", () => {
  const source = "<html><body>\n<p>Read the notes first.\n<!-- TODO:\nkeep\n-->\n</p>\n</body></html>\n";
  const [b] = fromSource(source, "html").blocks;
  assert.deepEqual([b.line, b.endLine, [...b.textLines]], [2, 2, [2]]);
  // a protected token is the block's text too: the block ends on its last line, and each of its lines holds text
  const tokens = "<html><body>\n<p>Use the command\n<code>make</code></p>\n<p>Run <code>make\nall</code>\nthen go.</p>\n<p>Then run <code>make\ninstall</code></p>\n</body></html>\n";
  assert.deepEqual(fromSource(tokens, "html").blocks.map((x) => [x.line, x.endLine, [...x.textLines].sort((p, q) => p - q)]), [[2, 3, [2, 3]], [4, 6, [4, 5, 6]], [7, 8, [7, 8]]]);
});

// Every word of a block's text stands in the source lines the block claims, line to endLine, and in
// its textLines where it has them: the lines edits.mjs lets an edit touch.
function assertLineRanges(format, source, label) {
  const lines = source.split(/\r?\n/);
  for (const b of fromSource(source, format).blocks) {
    const slice = lines.slice(b.line - 1, b.endLine ?? b.line).join("\n");
    const held = b.textLines ? [...b.textLines].map((l) => lines[l - 1]).join("\n") : slice;
    for (const w of b.text.replace(/⟦[^⟧]*⟧/g, " ").match(/[\p{L}\p{N}]+/gu) || []) {
      assert.ok(slice.includes(w), `${label}: "${w}" of [${b.sub}] "${b.text}" is not in lines ${b.line}-${b.endLine}`);
      assert.ok(held.includes(w), `${label}: "${w}" of [${b.sub}] "${b.text}" is not in its text lines ${[...(b.textLines ?? [])]}`);
    }
  }
}

test("every adapter: a block's line range holds all of its words", () => {
  for (const [name, format] of [["sample.md", "markdown"], ["sample.txt", "plain"], ["strings.txt", "plain"], ["page.html", "html"], ["onboard-page.html", "html"], ["onboard-template.html", "html"], ["SampleController.cs", "csharp"]])
    assertLineRanges(format, read(fixture(name)), name);
  const cases = [
    ["csharp", "/// <remarks>\n/// First line.\n/// <para>\n/// Second para text\n/// continues here.\n/// </para>\n/// <list type=\"bullet\">\n/// <item><description>An item\n/// on two lines.</description></item>\n/// </list>\n/// </remarks>\npublic void A() {}\n"],
    ["html", "<html><body>\n<p>Words&nbsp;and more\nIn order to go.</p>\n<p>One <!-- note -->\ntwo three.</p>\n<p>\n<!-- a -->\nFour <code>five</code>\n<!-- b -->\nsix <b\n>seven</b>.\n</p>\n</body></html>\n"],
    ["markdown", "A heading over\ntwo lines\n=========\n\nText.\n"],
  ];
  for (const [format, source] of cases) assertLineRanges(format, source, format);
});

test("every adapter: the exact lines a block starts and ends on", () => {
  const ranges = (format, source) => fromSource(source, format).blocks.map((b) => `${b.sub} ${b.line}-${b.endLine}`);
  assert.deepEqual(ranges("markdown", read(fixture("sample.md"))), [
    "h1 6-6", "p 8-9", "h2 13-13", "li 15-15", "li 16-16", "li 17-17", "li 19-19", "li 20-20", "li 21-21",
    "cell 27-27", "cell 27-27", "cell 29-29", "cell 29-29", "cell 30-30", "cell 30-30", "blockquote 32-33", "p 35-35", "h2 41-41", "p 43-43",
  ]);
  assert.deepEqual(ranges("markdown", "\r\nOne\r\ntwo.\r\n\r\n- A\r\n  b\r\n\r\nTitle\r\n===\r\n"), ["p 2-3", "li 5-6", "h1 8-8"]);
  assert.deepEqual(ranges("plain", read(fixture("sample.txt"))), ["p 1-1", "p 3-3", "li 4-4", "li 5-5", "p 7-7"]);
  assert.deepEqual(ranges("plain", "\nTo start, open\nthe room and read it.\n- An item\nthat goes on.\n"), ["p 2-3", "li 4-5"]);
  assert.deepEqual(ranges("csharp", '/// <summary>\n/// One\n/// two.\n/// </summary>\n/// <param name="a">\n/// Three.</param>\n[SwaggerResponse(200, "Four.")]\npublic void A(int a) {}\n'), ["summary 1-4", "param a 5-6", "response 200 7-7"]);
  assert.deepEqual(ranges("html", "<html><body>\n<h1>One</h1>\n<p>\nTwo\nthree.\n</p>\n</body></html>\n"), ["h1 2-2", "p 3-5"]);
});

test("inline: a numeric reference up to U+10FFFF is decoded, one past it stays as written", () => {
  assert.equal(decodeEntities("&#1114111;"), String.fromCodePoint(0x10ffff));
  assert.equal(decodeEntities("&#x10FFFF;"), String.fromCodePoint(0x10ffff));
  assert.equal(decodeEntities("&#1114112;"), "&#1114112;");
});

test("inline: sentence punctuation stays outside a path", () => {
  const parts = protectInline("The log is /var/log/backup.log. Then");
  assert.deepEqual(parts, ["The log is ", { protect: "/var/log/backup.log" }, ". Then"]);
});

test("inline: an HTML tag is not a placeholder, and 'and/or' is not a path", () => {
  assert.deepEqual(protectInline("read and/or write <b>"), ["read and/or write <b>"]);
});

test("inline: status codes go into ⟦ ⟧ only in API documentation", () => {
  assert.deepEqual(protectInline("It returns 404."), ["It returns 404."]);
  assert.deepEqual(protectInline("It returns 404.", { statusCodes: true }), ["It returns ", { protect: "404" }, "."]);
});

test("plain: paragraphs and list items; a run of short strings becomes [str]", async () => {
  const plain = await judgeView("plain", read(fixture("sample.txt")));
  assert.deepEqual(plain.map((b) => b.tag), ["p", "p", "li", "li", "p"]);
  const strings = await judgeView("plain", read(fixture("strings.txt")));
  assert.ok(strings.every((b) => b.tag === "str"));
  assert.equal(strings.length, 6);
});

test("csharp: doc comment elements, <para> and <list>, SwaggerResponse strings; <example> and // skipped", async () => {
  const blocks = await judgeView("csharp", read(fixture("SampleController.cs")));
  const tags = blocks.map((b) => b.tag);
  for (const tag of ["summary", "remarks", "li", "param roomId", "returns", "response 200", "response 403", "response 404"]) {
    assert.ok(tags.includes(tag), `${tag} expected in ${tags}`);
  }
  const all = texts(blocks);
  assert.ok(!all.includes("GetQuotaAsync(5)"), "<example> must not reach the judge");
  assert.ok(!all.includes("ordinary comment"), "a // comment must not reach the judge");
  assert.ok(all.includes('The room "was not" found'), "a verbatim string literal is unescaped");
  assert.ok(all.includes("⟦roomId⟧") && all.includes("⟦ASC.Files.Core.RoomQuotaSettings⟧") && all.includes("⟦null⟧"));
  assert.ok(all.includes("⟦GET api/2.0/files/rooms/{roomId}/quota⟧") && all.includes("⟦403⟧"));
  assert.ok(all.includes("see the quota guide for"), "<see href> keeps its text");
  assert.equal(blocks.find((b) => b.tag === "param roomId").section, "GetQuotaAsync");
  assert.equal(blocks.find((b) => b.text === "The quota is exceeded.").section, "Exceeded");
});

test("csharp: text in a comment, a string or a //// line is not extracted; // inside a string is no comment", async () => {
  const source = [
    "#region Don't break here",
    "/// <summary>The live summary.</summary>",
    '[SwaggerResponse(200, "See https://example.com/a // b", typeof(int))]',
    '// [SwaggerResponse(404, "Commented one.")]',
    '/* [SwaggerResponse(405, "Commented two.")]',
    "/// <summary>Commented three.</summary>",
    '[SwaggerResponse(406, "Commented four.")] */',
    '[HttpGet("a//b")] [SwaggerResponse(201, "Live after a URL.")] // [SwaggerResponse(407, "Commented five.")]',
    "[SwaggerResponse(202, @\"Live \"\"verbatim\"\" C:\\\")]",
    "public string Get(char c = '\"') => @\"",
    "/// <summary>In a string.</summary>",
    '[SwaggerResponse(408, ""In a string."")]";',
    "//// <summary>Commented six.</summary>",
    'public string B => $"{(c ? "/*" : $"{x}//")}{{"; // it\'s',
    '[SwaggerResponse(203, "Live at the end.")]',
    "public int C() => 1;",
    "",
  ].join("\n");
  const blocks = await judgeView("csharp", source);
  assert.deepEqual(blocks.map((b) => b.tag), ["summary", "response 200", "response 201", "response 202", "response 203"]);
  assert.equal(blocks[1].text, "See ⟦https://example.com/a⟧ // b");
  assert.match(blocks[3].text, /^Live "verbatim" /);
});

test("csharp: a see href address is protected and hidden", () => {
  const { tokens } = fromSource(read(fixture("SampleController.cs")), "csharp");
  assert.equal(tokens["LINK https://example.com/quotas"], 1);
});

// The line of a JSON value is the line of its own key: blocks as [sub, line] pairs.
const jsonLines = (lines) => fromSource(lines.join("\n"), "openapi").blocks.map((b) => [b.sub, b.line]);

test("openapi JSON: a repeated description keeps its own line", () => {
  const doc = [
    '{"openapi": "3.0.1", "info": {"title": "t", "version": "1"}, "paths": {"/a": {',
    '  "get": {"responses": {"200": {',
    '    "description": "OK"}}},',
    '  "put": {"responses": {"200": {',
    '    "description": "OK"}}}}}}',
  ];
  assert.deepEqual(jsonLines(doc), [["response 200", 3], ["response 200", 5]]);
});

test("openapi JSON: the same text in an earlier field does not take the description's line", () => {
  const doc = [
    '{"openapi": "3.0.1", "info": {"title": "t", "version": "1"}, "components": {"schemas": {"A": {"properties": {"p": {',
    '  "example": "Repeated text.",',
    '  "description": "Repeated text."}}}}}}',
  ];
  assert.deepEqual(jsonLines(doc), [["property p", 3]]);
});

test("openapi JSON: numeric keys out of order in the file keep their lines", () => {
  const doc = [
    '{"openapi": "3.0.1", "info": {"title": "t", "version": "1"}, "paths": {"/a": {"get": {"responses": {',
    '  "404": {"description": "Not found."},',
    '  "200": {"description": "Done."}}}}}}',
  ];
  assert.deepEqual(jsonLines(doc), [["response 200", 3], ["response 404", 2]]);
});

test("openapi JSON: every paragraph of a description is on the line of its key", () => {
  const doc = [
    '{"openapi": "3.0.1", "info": {"title": "t", "version": "1"}, "paths": {"/a": {"get": {',
    '  "description": "First paragraph.\\n\\nSecond paragraph.\\n\\n- An item.",',
    '  "responses": {}}}}}',
  ];
  assert.deepEqual(jsonLines(doc), [["description", 2], ["description", 2], ["li", 2]]);
});

test("openapi YAML: a parameter's description carries the parameter's name, wherever `name` stands", () => {
  const doc = [
    "openapi: 3.0.1",
    "paths:",
    "  /a/{id}:",
    "    get:",
    "      parameters:",
    "        - name: id",
    "          in: path",
    "          description: The room ID.",
    "        - in: query",
    "          description: The text to find.",
    "          schema:",
    "            type: string",
    "            description: Any text.",
    "          name: 'search'",
    "      responses: {}",
  ].join("\n");
  assert.deepEqual(fromSource(doc, "openapi").blocks.map((b) => b.sub), ["param id", "param search", "param search"]);
  const component = ["openapi: 3.0.1", "components:", "  parameters:", "    RoomId:", "      description: The room ID.", "      name: roomId"].join("\n");
  assert.deepEqual(fromSource(component, "openapi").blocks.map((b) => b.sub), ["param roomId"]);
});

test("openapi: JSON and YAML give the same blocks", async () => {
  const json = await judgeView("openapi", read(fixture("openapi.json")));
  const yaml = await judgeView("openapi", read(fixture("openapi.yaml")));
  const strip = (bs) => bs.map((b) => `${b.section}|${b.tag}|${b.text}`);
  const j = strip(json);
  const y = strip(yaml);
  assert.equal(y.length, j.length);
  // the YAML fixture differs on purpose in one text only
  assert.deepEqual(y.filter((x) => !x.includes("room quota")), j.filter((x) => !x.includes("room quota")));
  assert.ok(y.includes("schema Quota|description|A room quota, it's per room."));
  assert.ok(j.includes("GET /api/2.0/files/rooms/{roomId}/quota|heading|Get the room quota"));
  assert.ok(json.some((b) => b.tag === "param roomId"));
});

test("format by file", () => {
  assert.equal(detectFormat("a/b.md", ""), "markdown");
  assert.equal(detectFormat("a/b.cs", ""), "csharp");
  assert.equal(detectFormat("a/b.htm", ""), "html");
  assert.equal(detectFormat("a/b", ""), "plain");
  assert.equal(detectFormat("a/b.json", '{"openapi":"3.0.1"}'), "openapi");
  assert.equal(detectFormat("a/b.json", '{"key":"value"}'), null);
  assert.equal(detectFormat("a/b.resx", ""), null);
});

test("html: a skipped element cut off in its closing tag ends with the file", () => {
  for (const end of ["</script", "</script ", "</script\n"]) {
    const file = join(tmp(), "cut.html");
    writeFileSync(file, `<p>The room is open.</p><script>x()${end}`);
    // a parser that starts again from the top never ends: stop it by its memory and by time
    const r = run("measure.mjs", [file, "--no-tools"], { timeout: 10_000, env: { ...process.env, NODE_OPTIONS: "--max-old-space-size=200" } });
    assert.equal(r.status, 0, JSON.stringify(end));
  }
});

test("csharp: the section is the member below the comment, however it is declared", () => {
  const section = (declaration) => fromSource(`/// <summary>One text.</summary>\n${declaration}\n`, "csharp").blocks[0].section;
  for (const [declaration, name] of [
    ["public IEnumerable<JsonElement> RoomIds { get; set; } = new List<JsonElement>();", "RoomIds"],
    ["public Guid Id { get; set; } = Guid.NewGuid();", "Id"],
    ["public string SaveUrl => Common.GetFullAbsolutePath(_url);", "SaveUrl"],
    ["public List<string> Names { get; set; } = new();", "Names"],
    ["[JsonPropertyName(\"a\")] public string Name { get; set; }", "Name"],
    ["[Attr]\n[Other(typeof(A[]), \"]\")]\npublic string Name { get; set; }", "Name"],
    ["public string Name // Old() name\n{ get; set; }", "Name"],
    ["public Dictionary<string, string>\n    Name { get; set; }", "Name"],
    ["public (int a, string b) Pair { get; set; }", "Pair"],
    ["public Task<(int a, string b)> GetPair(int a = 1) => null;", "GetPair"],
    ["public (int a, string b) GetPair<T>(int a) where T : class { }", "GetPair"],
    ["public record struct Quota(int A);", "Quota"],
    ["public sealed class Box<T> : List<T> where T : struct", "Box"],
    ["public Box(int a) : base(a) { }", "Box"],
    ["public string this[int i] => Items(i);", "this"],
    ["public int[] Sizes;", "Sizes"],
    ["public string? Title = null;", "Title"],
    ["#if DEBUG\npublic int Debug;\n#endif", "Debug"],
    ["Admin = 1,", "Admin"],
    ["Admin,", "Admin"],
    ["Admin\n}", "Admin"],
    ["public static bool operator ==(A a, A b) => true;", "operator"],
    ["", ""],
  ]) assert.equal(section(declaration), name, declaration);
});

test("csharp: comments and CDATA in a doc comment, a closing tag that starts like another, escapes of a string", () => {
  const view = (source) => fromSource(source, "csharp").blocks.map((b) => `${b.text} ${b.line}-${b.endLine}`);
  assert.deepEqual(view("/// <summary>One <!-- hidden words -->two.</summary>\npublic int A;\n"), ["One two. 1-1"]);
  assert.deepEqual(view("/// <summary><![CDATA[a <b> &amp; c]]></summary>\npublic int A;\n"), ["a <b> &amp; c 1-1"]);
  assert.deepEqual(view('/// <param name="a">See <paramref name="b"></paramref> and\n/// more\n/// text.</param>\npublic void A(int a, int b) {}\n'), ["See ⟦b⟧ and more text. 1-3"]);
  assert.deepEqual(view("/// <Summary>One.</Summary>\n/// <remarks>Two.</remarks>\npublic int A;\n"), ["One. 1-1", "Two. 2-2"]);
  assert.deepEqual(view('[SwaggerResponse(200, "\\x41 \\U0001F600 \\u0042 \\\\x")]\npublic int A;\n'), ["A \u{1F600} B \\x 1-1"]);
});

test("html: attributes in every way they are quoted", () => {
  const file = (source) => fromSource(source, "html");
  assert.equal(file("<html lang='de'><body><p>Ein Satz.</p></body></html>").adapted.declaredLang, "de");
  assert.equal(file("<html data-lang=x lang=de><body><p>Ein Satz.</p></body></html>").adapted.declaredLang, "de");
  assert.equal(file("<section data-id=\"x\" id='limits'><p>One text.</p></section>").blocks[0].section, "limits");
  const alt = file("<img src=\"x\"\n  alt='Two words'>\n<p>Text.</p>\n").blocks[0];
  assert.deepEqual([alt.text, alt.line, alt.endLine], ["Two words", 2, 2]);
});

test("markdown: every escape of CommonMark is removed, and the backslash of a hard line break", () => {
  const text = (source) => fromSource(source, "markdown").blocks.map((b) => b.text);
  const all = [...Array(127).keys()].map((c) => String.fromCharCode(c)).filter((c) => /[!-/:-@[-`{-~]/.test(c));
  assert.equal(all.length, 32);
  for (const c of all) assert.deepEqual(text(`One \\${c} two.\n`), [`One ${c} two.`], c);
  assert.deepEqual(text("Costs 5\\% \\& \\$x\\, a \\\nb.\n"), ["Costs 5% & $x, a b."]);
  assert.deepEqual(text("Escaped \\&nbsp; stays.\n"), ["Escaped &nbsp; stays."]);
  assert.deepEqual(text("A path C:\\Dir \\w here.\n"), ["A path ⟦C:\\Dir⟧ \\w here."]);
  assert.deepEqual(text("Run `a \\\nb` now.\n"), ["Run ⟦a \\ b⟧ now."]);
});

test("markdown: what only looks like a fence, a definition or a table is text", () => {
  const text = (source) => fromSource(source, "markdown").blocks.map((b) => b.text);
  assert.deepEqual(text("```npm run x``` starts the client.\n\nMore text.\n"), ["⟦npm run x⟧ starts the client.", "More text."]);
  assert.deepEqual(text("- An item\n  ~~~\n  code\ntext left of it.\n"), ["An item", "text left of it."]);
  assert.deepEqual(text("[^1]: The quota is small.\n"), ["^1: The quota is small."]);
  assert.deepEqual(text("[^1]: Deprecated.\n"), ["^1: Deprecated."]);
  assert.ok(text("[Note]: this is a sentence.\n")[0].endsWith("this is a sentence."));
  assert.equal(text("One text\n[label]: address\nmore.\n").length, 1);
  assert.deepEqual(text('[a]: https://a.example "A title"\n[b]: <https://b.example>\n\nText.\n'), ["Text."]);
  assert.match(text('[a]: https://a.example\n"A title"\n')[0], /A title/);
  assert.deepEqual(text("This uses a | b here\n---\n"), ["This uses a | b here"]);
  assert.deepEqual(text("| a | b |\n|---|---|\n| c | d |\n"), ["a", "b", "c", "d"]);
  assert.deepEqual(text("# Learn C#\n\n## The end ##\n"), ["Learn C#", "The end"]);
});

test("markdown: a comment, a script or a style that is not closed in a list item ends with the item", () => {
  const text = (source) => fromSource(source, "markdown").blocks.map((b) => b.text);
  const rest = ["Item two.", "Next", "Text."];
  for (const open of ["<!-- TODO: expand", "<script>", "<style>"]) {
    assert.deepEqual(text(`- ${open}\n- Item two.\n\n## Next\n\nText.\n`), rest, open);
    assert.deepEqual(text(`- One.\n\n  ${open}\n  hidden\n- Item two.\n\n## Next\n\nText.\n`), ["One.", ...rest], open);
    // a marker that cannot interrupt a paragraph starts no item, and no comment in it
    assert.match(text(`A line of text and\n5. ${open}\nmore of it.\n\nText.\n`)[0], /more of it\.$/, open);
  }
  assert.deepEqual(text("- <!-- a\n\n  b -->\n- Item two.\n"), ["Item two."]);
  // the next item is text, also when its line holds the end mark
  assert.deepEqual(text("- <!-- TODO: expand\n- Item two. <!-- note -->\n- Item three.\n"), ["Item two.", "Item three."]);
  assert.match(text("- <script>\n- Item two. </script>\n- Item three.\n")[0], /^Item two\./);
});

test("markdown: a number indented by four columns or more in its container starts no item, so a comment after it is part of the line", () => {
  const text = (source) => fromSource(source, "markdown").blocks.map((b) => b.text).join("|");
  assert.match(text("   - Rooms of the team\n    5. <!-- never closed text\n"), /Rooms of the team 5\. <!-- never closed text/);
  assert.doesNotMatch(text("   - Rooms of the team\n   5. <!-- never closed text\n"), /never closed/);
});

test("markdown: a comment or a script in a numbered item right after another item is no text", () => {
  const text = (source) => fromSource(source, "markdown").blocks.map((b) => b.text);
  assert.deepEqual(text("- One.\n5. <!-- TODO\n\n   expand the text -->\n\nEnd.\n"), ["One.", "End."]);
  assert.deepEqual(text("- One.\n2. <script>\n   let x = 1;\n\n   let y = 2;\n   </script>\n\nEnd.\n"), ["One.", "End."]);
  assert.deepEqual(text("- One.\n  - In.\n  5. <!-- TODO\n\n     expand -->\n\nEnd.\n"), ["One.", "In.", "End."]);
});

test("markdown: the address of a definition is a protected token, in brackets too", () => {
  for (const address of ["<Old guide of rooms.md>", "https://a.example/x"])
    assert.ok(fromSource(`See [g].\n\n[g]: ${address}\n`, "markdown").adapted.extraTokens.includes(address.replace(/[<>]/g, "")), address);
});

test("csharp: a response after an array in the same brackets keeps its section", () => {
  const source = '[Foo(new[] { 1 }), SwaggerResponse(200, "Good text")]\npublic void M() { }\n';
  assert.equal(fromSource(source, "csharp").blocks[0].section, "M");
});

test("markdown and csharp: a long run of spaces is read in linear time", () => {
  for (const [format, source] of [["markdown", `# a${" ".repeat(4_000)}x\n`], ["csharp", `[SwaggerResponse(${" ".repeat(4_000)}`]]) {
    const start = performance.now();
    fromSource(source, format);
    assert.ok(performance.now() - start < 500, `${format}: ${performance.now() - start} ms`);
  }
});
