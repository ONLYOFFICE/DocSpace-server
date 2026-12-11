// edits.mjs apply and revert: only an exact, unique place is changed, protected tokens
// are kept, line breaks and the BOM survive, and revert leaves later edits by others alone.

import { test } from "node:test";
import assert from "node:assert/strict";
import { basename, dirname, join } from "node:path";
import { chmodSync, existsSync, readFileSync, symlinkSync, writeFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { read, run, tmp } from "./helpers.mjs";

const BOM = "\uFEFF";

// A Markdown file with CRLF and a BOM, its snapshot, and an edits.json for the given edits.
function setup(edits, { source } = {}) {
  const dir = tmp();
  const file = join(dir, "doc.md");
  writeFileSync(file, BOM + (source ?? "# Quota\r\n\r\nIn order to change the quota of 50%, use `quota` in the settings.\r\nThe room is the room.\r\n"));
  const snap = join(dir, "before.json");
  assert.equal(run("measure.mjs", [file, "--no-tools", `--json=${snap}`]).status, 0);
  const editsPath = join(dir, "edits.json");
  writeFileSync(editsPath, JSON.stringify({ snapshots: { [file]: snap }, edits: edits.map((e, i) => ({ n: i + 1, file, rule: "R6", ...e })) }));
  return { dir, file, editsPath, log: join(dir, "applied.json") };
}
const apply = (s) => run("edits.mjs", ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`]);
const statuses = (s) => JSON.parse(readFileSync(s.log, "utf8")).edits.map((e) => e.status);
const bytes = (f) => readFileSync(f, "utf8");

test("apply: a unique place is changed; CRLF and the BOM survive; revert restores the bytes", () => {
  const s = setup([{ was: "In order to change", became: "To change" }]);
  const before = bytes(s.file);
  assert.equal(apply(s).status, 0);
  assert.deepEqual(statuses(s), ["applied"]);
  const after = bytes(s.file);
  assert.ok(after.startsWith(BOM + "# Quota\r\n\r\nTo change the quota"));
  assert.equal(after.split("\r\n").length, before.split("\r\n").length);
  assert.equal(run("edits.mjs", ["revert", `--log=${s.log}`]).status, 0);
  assert.equal(bytes(s.file), before);
});

test("apply: was and became written with LF follow the file's CRLF", () => {
  const s = setup([{ was: "the settings.\nThe room", became: "the settings.\nEach room" }]);
  apply(s);
  assert.deepEqual(statuses(s), ["applied"]);
  assert.ok(bytes(s.file).includes("the settings.\r\nEach room"));
});

test("apply: ambiguous, not found, empty and non-unique became are refused, the file untouched", () => {
  const s = setup([
    { was: "room", became: "space" },
    { was: "no such text", became: "x" },
    { was: "In order to change", became: "" },
    { was: "The room is the room.", became: "the settings." },
  ]);
  const before = bytes(s.file);
  apply(s);
  assert.deepEqual(statuses(s), ["ambiguous", "not-found", "rejected", "rejected"]);
  assert.equal(bytes(s.file), before);
});

test("apply: an edit that changes a number, a ⟦ ⟧ token or a link address is undone (protect)", () => {
  const s = setup([
    { was: "quota of 50%", became: "quota of 40%" },
    { was: "use `quota`", became: "use `quotas`" },
    { was: "In order to change", became: "To change" },
  ]);
  apply(s);
  assert.deepEqual(statuses(s), ["protect", "protect", "applied"]);
  const after = bytes(s.file);
  assert.ok(after.includes("50%") && after.includes("`quota`"));
});

test("apply: a file changed since its snapshot is refused as a whole", () => {
  const s = setup([{ was: "In order to change", became: "To change" }]);
  writeFileSync(s.file, bytes(s.file).replace("50%", "60%"));
  apply(s);
  assert.deepEqual(statuses(s), ["rejected"]);
  // a snapshot whose tokens another version of the skill read differently is refused the same way, and
  // the detail names both causes
  const old = setup([{ was: "In order to change", became: "To change" }]);
  const snapPath = JSON.parse(readFileSync(old.editsPath, "utf8")).snapshots[old.file];
  const snap = JSON.parse(readFileSync(snapPath, "utf8"));
  writeFileSync(snapPath, JSON.stringify({ ...snap, tokens: { ...snap.tokens, "make all": 1 } }));
  apply(old);
  assert.deepEqual(statuses(old), ["rejected"]);
  assert.match(JSON.parse(readFileSync(old.log, "utf8")).edits[0].detail, /the file, or the skill's reading of it, changed since the snapshot/);
});

test("apply: an OpenAPI document is report only", () => {
  const dir = tmp();
  const file = join(dir, "doc.json");
  writeFileSync(file, JSON.stringify({ openapi: "3.0.1", info: { title: "t", version: "1" }, paths: { "/a": { get: { summary: "In order to get a", responses: {} } } } }, null, 2));
  const snap = join(dir, "before.json");
  run("measure.mjs", [file, "--no-tools", `--json=${snap}`]);
  const editsPath = join(dir, "edits.json");
  writeFileSync(editsPath, JSON.stringify({ snapshots: { [file]: snap }, edits: [{ n: 1, file, was: "In order to get", became: "Get" }] }));
  const log = join(dir, "applied.json");
  run("edits.mjs", ["apply", `--edits=${editsPath}`, `--log=${log}`]);
  assert.deepEqual(JSON.parse(readFileSync(log, "utf8")).edits.map((e) => e.status), ["rejected"]);
});

test("revert --only: the chosen edit only; an edit someone changed later is named and left alone", () => {
  const s = setup([
    { was: "In order to change", became: "To change" },
    { was: "in the settings.", became: "in Settings." },
    { was: "# Quota", became: "# Room quota" },
  ]);
  apply(s);
  assert.deepEqual(statuses(s), ["applied", "applied", "applied"]);
  // the user rewrites the place of #3 after the skill, and adds a line elsewhere
  writeFileSync(s.file, bytes(s.file).replace("# Room quota", "# Storage quota").replace("The room is", "Note.\r\nThe room is"));
  let r = run("edits.mjs", ["revert", `--log=${s.log}`, "--only=2"]);
  assert.match(r.stdout, /#2 reverted/);
  assert.ok(bytes(s.file).includes("To change") && bytes(s.file).includes("in the settings."));
  r = run("edits.mjs", ["revert", `--log=${s.log}`]);
  assert.match(r.stdout, /#1 reverted/);
  assert.match(r.stdout, /#3 not reverted/);
  assert.ok(bytes(s.file).includes("# Storage quota") && bytes(s.file).includes("Note.\r\n") && bytes(s.file).includes("In order to change"));
  r = run("edits.mjs", ["revert", `--log=${s.log}`, "--only=2"]);
  assert.match(r.stdout, /#2 already reverted/);
});

test("usage errors and a missing input exit 2", () => {
  assert.equal(run("edits.mjs", []).status, 2);
  assert.equal(run("edits.mjs", ["apply"]).status, 2);
  const dir = tmp();
  const r = run("edits.mjs", ["apply", `--edits=${join(dir, "none.json")}`, `--log=${join(dir, "log.json")}`]);
  assert.equal(r.status, 2);
  assert.doesNotMatch(r.stderr, /at .*edits\.mjs:\d+/, "a message, not a stack trace");
});

// A file of any format with its snapshot, for the tests below.
function fileWith(dir, name, source) {
  const file = join(dir, name);
  writeFileSync(file, source);
  const snap = join(dir, `${name}.json`);
  assert.equal(run("measure.mjs", [file, "--no-tools", "--type=reference", `--json=${snap}`]).status, 0);
  return { file, snap };
}
const applyEdits = (dir, snapshots, edits, log = join(dir, "applied.json")) => {
  const editsPath = join(dir, `edits-${Math.random().toString(36).slice(2)}.json`);
  writeFileSync(editsPath, JSON.stringify({ snapshots, edits }));
  return { ...run("edits.mjs", ["apply", `--edits=${editsPath}`, `--log=${log}`]), log };
};
const logStatuses = (log) => JSON.parse(readFileSync(log, "utf8")).edits.map((e) => e.status);

test("apply and revert: a file that is not UTF-8 is not rewritten, its bytes stay as they are", () => {
  const dir = tmp();
  const file = join(dir, "cp.txt");
  const cp1252 = Buffer.from("In order to change the caf\xe9 menu, open it.\n", "latin1");
  writeFileSync(file, cp1252);
  const snap = join(dir, "cp.json");
  run("measure.mjs", [file, "--no-tools", "--type=instruction", `--json=${snap}`]);
  const r = applyEdits(dir, { [file]: snap }, [{ n: 1, file, was: "In order to change", became: "To change" }]);
  assert.deepEqual(logStatuses(r.log), ["rejected"]);
  assert.ok(readFileSync(file).equals(cp1252));
  // an edit applied while the file was UTF-8, and the file saved as cp1252 afterwards
  const u = fileWith(dir, "u.txt", "In order to change the menu, open it.\n");
  const a = applyEdits(dir, { [u.file]: u.snap }, [{ n: 1, file: u.file, was: "In order to change", became: "To change" }], join(dir, "u-log.json"));
  assert.deepEqual(logStatuses(a.log), ["applied"]);
  const saved = Buffer.from("To change the caf\xe9 menu, open it.\n", "latin1");
  writeFileSync(u.file, saved);
  assert.match(run("edits.mjs", ["revert", `--log=${a.log}`]).stdout, /#1 not reverted: .* is not UTF-8/);
  assert.ok(readFileSync(u.file).equals(saved));
});

test("apply: a bad input of a later file leaves the earlier files as they were and writes no log", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", "The room keeps the files of a team.\n");
  const b = join(dir, "b.md");
  writeFileSync(b, "The folder keeps old files.\n");
  const before = readFileSync(a.file, "utf8");
  const r = applyEdits(dir, { [a.file]: a.snap }, [
    { n: 1, file: a.file, was: "keeps the files", became: "holds the files" },
    { n: 2, file: b, was: "keeps old", became: "holds old" },
  ]);
  assert.equal(r.status, 2);
  assert.equal(readFileSync(a.file, "utf8"), before);
  assert.ok(!existsSync(r.log));
});

test("apply: a log in a folder that does not exist yet is created", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", "The room keeps the files of a team.\n");
  const r = applyEdits(dir, { [a.file]: a.snap }, [{ n: 1, file: a.file, was: "keeps the files", became: "holds the files" }], join(dir, "new", "applied.json"));
  assert.equal(r.status, 0, r.stderr);
  assert.deepEqual(logStatuses(r.log), ["applied"]);
});

test("apply again with the same log adds to it; revert of all undoes both runs", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", "In order to change the room, the owner opens its settings.\n");
  const before = readFileSync(a.file, "utf8");
  const first = applyEdits(dir, { [a.file]: a.snap }, [
    { n: 1, file: a.file, was: "In order to change", became: "To change" },
    { n: 2, file: a.file, was: "the owner open its", became: "the owner opens the" },
  ]);
  assert.deepEqual(logStatuses(first.log), ["applied", "not-found"]);
  applyEdits(dir, { [a.file]: a.snap }, [{ n: 2, file: a.file, was: "the owner opens its", became: "the owner opens the" }]);
  assert.deepEqual(logStatuses(first.log), ["applied", "not-found", "applied"]);
  assert.equal(readFileSync(a.file, "utf8"), "To change the room, the owner opens the settings.\n");
  const r = run("edits.mjs", ["revert", `--log=${first.log}`]);
  assert.match(r.stdout, /#2 reverted/);
  assert.match(r.stdout, /#1 reverted/);
  assert.equal(readFileSync(a.file, "utf8"), before);
});

test("apply: an edit outside the extracted text is refused (outside)", () => {
  const dir = tmp();
  const cs = fileWith(dir, "A.cs", "/// <summary>Returns the file.</summary>\npublic int GetFile(int id) => id;\n");
  const md = fileWith(dir, "b.md", "Run the build.\n\n```\nrm -rf build\n```\n");
  const r = applyEdits(dir, { [cs.file]: cs.snap, [md.file]: md.snap }, [
    { n: 1, file: cs.file, was: "public int GetFile", became: "private long GetFile" },
    { n: 2, file: md.file, was: "rm -rf build", became: "rm -rf /" },
    { n: 3, file: cs.file, was: "Returns the file.", became: "Gets the file." },
  ]);
  // the log keeps the order the edits ran in: file by file
  assert.deepEqual(logStatuses(r.log), ["outside", "applied", "outside"]);
  assert.ok(read(cs.file).includes("public int GetFile") && read(md.file).includes("rm -rf build"));
});

test("apply: an edit that swaps two numbers or changes a response code is undone (protect)", () => {
  const dir = tmp();
  const md = fileWith(dir, "a.md", "Files are kept for 5 days, up to 10 MB each.\n");
  const cs = fileWith(dir, "A.cs", '[SwaggerResponse(404, "The room is not found.")]\npublic int Get() => 1;\n');
  const r = applyEdits(dir, { [md.file]: md.snap, [cs.file]: cs.snap }, [
    { n: 1, file: md.file, was: "kept for 5 days, up to 10 MB", became: "kept for 10 days, up to 5 MB" },
    { n: 2, file: cs.file, was: '(404, "The room is not found.")', became: '(403, "The room is not found.")' },
  ]);
  assert.deepEqual(logStatuses(r.log), ["protect", "protect"]);
  assert.match(JSON.parse(readFileSync(r.log, "utf8")).edits[1].detail, /order: BLOCK prose response 404 became BLOCK prose response 403/);
});

test("apply: prose on every line of a block can be edited: a C# <para> and <item>, HTML with entities, a setext heading", () => {
  const dir = tmp();
  const cs = fileWith(dir, "A.cs", [
    "/// <remarks>",
    "/// First line.",
    "/// <para>",
    "/// The list is",
    "/// returned in order to show the rooms.",
    "/// </para>",
    "/// <list type=\"bullet\">",
    "/// <item><description>An item that is",
    "/// shown in order to help.</description></item>",
    "/// </list>",
    "/// </remarks>",
    "public void A() {}",
    "",
  ].join("\n"));
  const html = fileWith(dir, "p.html", "<html><body>\n<p>Words&nbsp;and more\nIn order to go, read it.</p>\n</body></html>\n");
  const md = fileWith(dir, "s.md", "A heading made\nin order to wrap\n=========\n\nText.\n");
  // a <code> on a line of its own is a line of the block's text
  const code = fileWith(dir, "c.html", "<html><body>\n<p>Run\n<code>make</code>\nin order to build it.</p>\n</body></html>\n");
  const r = applyEdits(dir, { [cs.file]: cs.snap, [html.file]: html.snap, [md.file]: md.snap, [code.file]: code.snap }, [
    { n: 1, file: cs.file, was: "returned in order to show", became: "returned to show" },
    { n: 2, file: cs.file, was: "shown in order to help", became: "shown to help" },
    { n: 3, file: html.file, was: "In order to go", became: "To go" },
    { n: 4, file: md.file, was: "in order to wrap", became: "to wrap" },
    { n: 5, file: code.file, was: "Run\n<code>make</code>\nin order to build", became: "Run\n<code>make</code>\nto build" },
  ]);
  assert.deepEqual(logStatuses(r.log), ["applied", "applied", "applied", "applied", "applied"]);
});

// The short (8.3) name of a path on Windows, or null where there is none.
function shortName(path) {
  if (process.platform !== "win32") return null;
  const p = spawnSync("cmd", ["/d", "/c", `for %I in ("${path}") do @echo %~sI`], { encoding: "utf8", windowsVerbatimArguments: true });
  const short = (p.stdout || "").trim();
  return short && short.toLowerCase() !== path.toLowerCase() ? short : null;
}

test("apply: these spellings of one file are that file: relative, another case, a short name, a link to its folder", () => {
  const dir = tmp();
  const source = "In order to change the room, the owner opens its settings and saves them at the end.\n";
  const a = fileWith(dir, "alias.md", source);
  const link = join(dirname(dir), `${basename(dir)}-link`);
  symlinkSync(dir, link, "junction");
  const spellings = [
    ["relative", "alias.md"],
    ["link", join(link, "alias.md")],
    ...(process.platform === "win32" ? [["case", a.file.toUpperCase()]] : []),
    ...(shortName(dir) ? [["short name", join(shortName(dir), "alias.md")]] : []),
  ];
  const words = [["opens its", "opens the"], ["saves them", "stores them"], ["the room,", "a room,"], ["at the end", "at last"]];
  const edits = [{ n: 1, file: a.file, was: "In order to change", became: "To change" }];
  spellings.forEach(([, file], i) => edits.push({ n: i + 2, file, was: words[i][0], became: words[i][1] }));
  const editsPath = join(dir, "edits.json");
  writeFileSync(editsPath, JSON.stringify({ snapshots: { [a.file]: a.snap }, edits }));
  const r = run("edits.mjs", ["apply", `--edits=${editsPath}`, "--log=applied.json"], { cwd: dir });
  assert.equal(r.status, 0, r.stderr);
  const log = join(dir, "applied.json");
  assert.deepEqual(logStatuses(log), edits.map(() => "applied"), spellings.map(([name]) => name).join(", "));
  let expected = source.replace("In order to change", "To change");
  spellings.forEach((_, i) => (expected = expected.replace(words[i][0], words[i][1])));
  assert.equal(read(a.file), expected);
  assert.equal(run("edits.mjs", ["revert", "--log=applied.json"], { cwd: dir }).status, 0);
  assert.equal(read(a.file), source);
});

test("revert: edits of one file under two spellings are reverted together, last first", () => {
  const dir = tmp();
  const source = "In order to change the room, open it.\n";
  const a = fileWith(dir, "two.md", source);
  const editsPath = join(dir, "edits.json");
  // #2 rewrites the text #1 wrote: reverted file by spelling, #1 would come first and find nothing
  writeFileSync(editsPath, JSON.stringify({ snapshots: { [a.file]: a.snap }, edits: [
    { n: 1, file: a.file, was: "In order to change", became: "To change" },
    { n: 2, file: "two.md", was: "To change the room", became: "To alter the room" },
  ] }));
  run("edits.mjs", ["apply", `--edits=${editsPath}`, "--log=applied.json"], { cwd: dir });
  assert.equal(read(a.file), "To alter the room, open it.\n");
  run("edits.mjs", ["revert", "--log=applied.json"], { cwd: dir });
  assert.equal(read(a.file), source);
});

test("apply: plain text is compared by its tokens only; a full stop that turns [str] lines into [p] is applied", () => {
  const dir = tmp();
  const ui = fileWith(dir, "ui.txt", "Open the room\nShare the link\nDelete the file\n");
  const r = applyEdits(dir, { [ui.file]: ui.snap }, [
    { n: 1, file: ui.file, was: "Open the room", became: "Open the room." },
    { n: 2, file: ui.file, was: "Share the link", became: "Share the link." },
  ]);
  assert.deepEqual(logStatuses(r.log), ["applied", "applied"]);
});

test("apply: plain text keeps its lines: an edit across a line break, a new line break, a list marker or its number changed is undone (protect)", () => {
  const dir = tmp();
  const steps = fileWith(dir, "steps.txt", "To set up the room, follow these steps\nin the order given here.\n1. Open the room settings in order to start.\n2. Share the link with the people you invite.\n");
  const ui = fileWith(dir, "ui.txt", "Open the room\nShare the link with guests\nDelete the file\n");
  // two strings are too few for [str]: one [p] block holds both lines
  const two = fileWith(dir, "two.txt", "Open the room settings\nShare the link with guests\n");
  const r = applyEdits(dir, { [steps.file]: steps.snap, [ui.file]: ui.snap, [two.file]: two.snap }, [
    { n: 1, file: steps.file, was: "2. Share the link", became: "Share the link" },
    { n: 2, file: steps.file, was: "2. Share the link", became: "- Share the link" },
    { n: 3, file: steps.file, was: "these steps\nin the order", became: "these steps in the order" },
    { n: 4, file: steps.file, was: "in order to start", became: "to start" },
    { n: 5, file: ui.file, was: "Share the link with guests", became: "Share the link\nwith guests" },
    { n: 6, file: ui.file, was: "Delete the file", became: "Delete the file." },
    // the break moved: as many lines as before, but a word went from one UI string to the next
    { n: 7, file: two.file, was: "settings\nShare the link", became: "settings Share\nthe link" },
    // a line break in was is refused even when both lines keep their words where they were
    { n: 8, file: two.file, was: "settings\nShare the link", became: "settings\nShare a link" },
    // across two [str] blocks, and a was that only ends with the line break: protect as well
    { n: 9, file: ui.file, was: "room\nShare", became: "room\nOpen" },
    { n: 10, file: ui.file, was: "Delete the file.\n", became: "Delete it.\n" },
  ]);
  assert.deepEqual(logStatuses(r.log), ["protect", "protect", "protect", "applied", "protect", "applied", "protect", "protect", "protect", "protect"]);
  const details = JSON.parse(readFileSync(r.log, "utf8")).edits.map((e) => e.detail ?? "");
  assert.match(details[0], /line 4: item 2\. became text/);
  assert.match(details[1], /line 4: item 2\. became item -/);
  assert.match(details[2], /plain text: was spans a line break/);
  assert.match(details[4], /lines: 4 became 5/);
  assert.match(details[6], /plain text: was spans a line break/);
  assert.match(details[8], /plain text: was spans a line break/);
  assert.match(details[9], /plain text: was spans a line break/);
  assert.equal(read(two.file), "Open the room settings\nShare the link with guests\n");
});

test("apply: an edit in code that a task item, an ended list, a heading in a nested item or a quote leaves outside the text, or on an HTML block's line that holds no text of it, is refused (outside)", () => {
  const dir = tmp();
  const task = fileWith(dir, "task.md", "- [ ] Restart the service:\n\n      sudo systemctl restart docspace\n");
  const quote = fileWith(dir, "quote.md", "- Install the package.\n\n> Run it as root.\n\n    sudo systemctl restart docspace\n");
  // code after a setext heading in a nested item and in a "10." item, and code in a quote
  const nested = fileWith(dir, "nested.md", "- Install DocSpace.\n  - Then restart it:\n    =====\n        sudo systemctl restart docspace\n");
  const wide = fileWith(dir, "wide.md", "10. Restart the service\n\n    Restart\n    =======\n        sudo systemctl restart docspace\n");
  const quoted = fileWith(dir, "quoted.md", "> Run it as root:\n>\n>     sudo systemctl restart docspace\n");
  // a comment right after the text, on a line of its own after it, before it, between two lines of it;
  // a tag on a line of its own between two lines of the text
  const html = fileWith(dir, "p.html", [
    "<html><body>",
    "<p>Read the guide first.<!-- TODO:",
    "keep in order to match the first",
    "--></p>",
    "<p>Read the notes first.",
    "<!-- TODO:",
    "keep in order to match the second",
    "-->",
    "</p>",
    "<p>",
    "<!-- keep in order to match the third -->",
    "Read the list first.</p>",
    "<p>Open the room.",
    "<!-- keep in order to match the fourth -->",
    "Share the link.</p>",
    "<p>Open the folder",
    "<a",
    "  href=\"https://example.com/x\">in order to see</a> the files.</p>",
    // a comment indented on a line of its own between two indented lines of the text
    "<p>",
    "  Open the room settings.",
    "    <!-- keep in order to match the fifth -->",
    "  Share the room link.</p>",
    // a code token on the last line of a block, and one over two lines: their lines are the block's
    "<p>Use the command",
    "<code>make</code></p>",
    "<p>Run <code>make",
    "all</code> then go.</p>",
    "</body></html>",
    "",
  ].join("\n"));
  const r = applyEdits(dir, { [task.file]: task.snap, [quote.file]: quote.snap, [html.file]: html.snap, [nested.file]: nested.snap, [wide.file]: wide.snap, [quoted.file]: quoted.snap }, [
    { n: 1, file: task.file, was: "systemctl restart docspace", became: "systemctl stop docspace" },
    { n: 2, file: quote.file, was: "systemctl restart docspace", became: "systemctl stop docspace" },
    ...["first", "second", "third", "fourth"].map((w, k) => ({ n: 3 + k, file: html.file, was: `keep in order to match the ${w}`, became: `keep to match the ${w}` })),
    { n: 7, file: html.file, was: "Open the folder\n<a", became: "Open the folder\n<a class=\"x\"" },
    // the text around them stays editable, the line an inline tag shares with text too
    { n: 8, file: html.file, was: "Read the notes first.", became: "Read the notes." },
    { n: 9, file: html.file, was: "Read the list first.", became: "Read the list." },
    { n: 10, file: html.file, was: "Open the room.\n<!-- keep", became: "Open it.\n<!-- keep" },
    { n: 11, file: html.file, was: "in order to see", became: "to see" },
    { n: 12, file: html.file, was: "keep in order to match the fifth", became: "keep to match the fifth" },
    { n: 13, file: html.file, was: "Share the room link.", became: "Share its link." },
    { n: 14, file: html.file, was: "the command\n<code>", became: "the tool\n<code>" },
    { n: 15, file: html.file, was: "make\nall</code> then go.", became: "make\nall</code> and go." },
    ...[nested, wide, quoted].map((f, k) => ({ n: 16 + k, file: f.file, was: "systemctl restart docspace", became: "systemctl stop docspace" })),
  ]);
  assert.deepEqual(logStatuses(r.log), ["outside", "outside", "outside", "outside", "outside", "outside", "outside", "applied", "applied", "outside", "applied", "outside", "applied", "applied", "applied", "outside", "outside", "outside"]);
});

test("apply: code or markup on a line of a block is guarded only by its tokens and tag (formats.md)", () => {
  const dir = tmp();
  const cs = fileWith(dir, "A.cs", '[SwaggerResponse(200, "The room is found.", typeof(RoomDto))]\npublic int Get() => 1;\n');
  const html = fileWith(dir, "p.html", '<html><body>\n<p>Read <a href="https://example.com/docs">the guide</a> first.</p>\n</body></html>\n');
  const r = applyEdits(dir, { [cs.file]: cs.snap, [html.file]: html.snap }, [
    { n: 1, file: cs.file, was: "typeof(RoomDto)", became: "typeof(object)" },
    { n: 2, file: html.file, was: "https://example.com/docs", became: "https://example.com/other" },
  ]);
  assert.deepEqual(logStatuses(r.log), ["applied", "applied"]);
});

test("apply: a file that cannot be written leaves its edits as failed in the log, and exits 2", () => {
  const dir = tmp();
  const a = fileWith(dir, "ro.md", "In order to change the room, open it.\n");
  chmodSync(a.file, 0o444);
  try {
    const r = applyEdits(dir, { [a.file]: a.snap }, [{ n: 1, file: a.file, was: "In order to change", became: "To change" }]);
    assert.equal(r.status, 2);
    assert.deepEqual(logStatuses(r.log), ["failed"]);
    assert.equal(read(a.file), "In order to change the room, open it.\n");
  } finally {
    chmodSync(a.file, 0o644);
  }
});

test("apply: a snapshot that is not JSON exits 2 and leaves the file as it was", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", "In order to change the room, open it.\n");
  writeFileSync(a.snap, "not json");
  const r = applyEdits(dir, { [a.file]: a.snap }, [{ n: 1, file: a.file, was: "In order to change", became: "To change" }]);
  assert.equal(r.status, 2);
  assert.equal(read(a.file), "In order to change the room, open it.\n");
});

test("apply: overlapping occurrences make was ambiguous", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", "Go ab ab ab now.\n");
  const r = applyEdits(dir, { [a.file]: a.snap }, [{ n: 1, file: a.file, was: "ab ab", became: "xy ab" }]);
  assert.deepEqual(logStatuses(r.log), ["ambiguous"]);
});
