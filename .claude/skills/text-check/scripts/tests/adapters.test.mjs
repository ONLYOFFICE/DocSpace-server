// What each adapter extracts, how it tags the blocks and which tokens go into ⟦ ⟧.

import { test } from "node:test";
import assert from "node:assert/strict";
import { fixture, read, judgeView } from "./helpers.mjs";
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
    // the same blocks straight after the item, with no blank line between: each ends the list
    ...Object.fromEntries(
      [["heading", "# Setup"], ["quote", "> Run it as root."], ["fence", "```\napt install docspace\n```"], ["table", "| Key | Value |\n| --- | --- |"], ["HTML line", "<div>"], ["reference definition", "[guide]: https://example.com/g"], ["comment", "<!--\nnote\n-->"]]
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
