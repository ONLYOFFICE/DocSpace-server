// edits.mjs apply and revert: only an exact, unique place is changed, protected tokens
// are kept, line breaks and the BOM survive, and revert leaves later edits by others alone.

import { test } from "node:test";
import assert from "node:assert/strict";
import { basename, dirname, join } from "node:path";
import { chmodSync, existsSync, mkdirSync, readFileSync, readdirSync, realpathSync, symlinkSync, unlinkSync, writeFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { read, run, start, tmp } from "./helpers.mjs";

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
  ], { source: "# Quota\r\n\r\nThe owner sets it.\r\n\r\nIn order to change the quota of 50%, use `quota` in the settings.\r\nThe room is the room.\r\n" });
  apply(s);
  assert.deepEqual(statuses(s), ["applied", "applied", "applied"]);
  // the user rewrites the place of #3 after the skill, and adds a line elsewhere
  writeFileSync(s.file, bytes(s.file).replace("# Room quota", "# Storage quota").replace("the room.", "the big room."));
  let r = run("edits.mjs", ["revert", `--log=${s.log}`, "--only=2"]);
  assert.match(r.stdout, /#2 reverted/);
  assert.ok(bytes(s.file).includes("To change") && bytes(s.file).includes("in the settings."));
  r = run("edits.mjs", ["revert", `--log=${s.log}`]);
  assert.match(r.stdout, /#1 reverted/);
  assert.match(r.stdout, /#3 not reverted/);
  assert.ok(bytes(s.file).includes("# Storage quota") && bytes(s.file).includes("the big room.") && bytes(s.file).includes("In order to change"));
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

test("apply: a snapshot that is JSON but no snapshot leaves every file as it was and writes no log", () => {
  for (const bad of [{}, { format: "markdown" }, { tokens: {} }, { format: "none", tokens: {} }, null]) {
    const dir = tmp();
    const files = ["a.md", "b.md"].map((name) => fileWith(dir, name, "The room keeps the files of a team.\n"));
    writeFileSync(files[1].snap, JSON.stringify(bad));
    const before = files.map((f) => readFileSync(f.file, "utf8"));
    const r = applyEdits(dir, Object.fromEntries(files.map((f) => [f.file, f.snap])), files.map((f, i) => ({ n: i + 1, file: f.file, was: "keeps the files", became: "holds the files" })));
    assert.equal(r.status, 2, JSON.stringify(bad));
    assert.deepEqual(files.map((f) => readFileSync(f.file, "utf8")), before, JSON.stringify(bad));
    assert.ok(!existsSync(r.log), JSON.stringify(bad));
  }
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

test("apply: Markdown: a number on a wrapped line of an item, a backslash in code, a list marker or a task box changed is undone (protect)", () => {
  const dir = tmp();
  const md = fileWith(dir, "a.md", [
    "- The call returns",
    "401. Nothing changes after it.",
    "- Use the pattern `\\d+\\.txt` for the name.",
    "",
    "Steps:",
    "",
    "1. The call returns",
    "404. Nothing is saved then.",
    "3. [ ] Read the answer in order to go on.",
    "",
    "> The quote returns",
    "402. Nothing is paid.",
    "",
  ].join("\n"));
  const edits = [
    ["401. Nothing", "403. Nothing"],
    ["`\\d+\\.txt`", "`\\d+.txt`"],
    ["404. Nothing", "405. Nothing"],
    ["402. Nothing", "403. Nothing"],
    ["- Use the", "* Use the"],
    ["[ ] Read", "[x] Read"],
    ["in order to go on", "to go on"],
    ["Nothing changes after it", "Nothing changes later"],
  ].map(([was, became], i) => ({ n: i + 1, file: md.file, was, became }));
  const r = applyEdits(dir, { [md.file]: md.snap }, edits);
  assert.deepEqual(logStatuses(r.log), [...Array(6).fill("protect"), "applied", "applied"]);
});

// A .cs file whose texts the form tests edit; each `was` below is in it once.
const FORM_CS = [
  "namespace X;",
  "public class A",
  "{",
  "    /// <summary>",
  "    /// Returns the file that the caller owns now.",
  "    /// The answer is short and clear, &lt;b&gt; included.",
  "    /// </summary>",
  "    /// <param name=\"id\">The ID of the file, see <c>x</c>.</param>",
  '    [SwaggerResponse(200, "The file that the caller owns", typeof(int))]',
  '    [SwaggerResponse(404, @"The verbatim file is gone")]',
  "    public int Get(int id) => 1;",
  "}",
  "",
].join("\r\n");

test("apply: C#: an edit that breaks a doc comment or a string literal is undone (protect)", () => {
  const dir = tmp();
  const cs = fileWith(dir, "A.cs", FORM_CS);
  const cases = [
    ["a line without ///", "owns now.\n", "owns now.\n    Broken line here.\n"],
    ["a // line", "/// The answer is short", "// The answer is short"],
    ["a //// line", "/// The answer is short", "//// The answer is short"],
    ["a blank line in the comment", "owns now.\n", "owns now.\n\n"],
    ["a line separator", "owns now.", "owns\u2028now."],
    ["a bare quote", "The file that the caller owns\"", "The \"file\" that the caller owns\""],
    ["a doubled quote in a regular literal", "The file that the caller owns\"", "The \"\"file\"\" that the caller owns\""],
    ["an unknown escape", "The file that the caller owns\"", "The file\\d that the caller owns\""],
    ["a line break in a literal", "The file that the caller owns\"", "The file\n that the caller owns\""],
    ["an escaped quote in a verbatim literal", "The verbatim file", "The \\\"verbatim\\\" file"],
    ["a closing quote lost", "is gone\")]", "is gone)]"],
    ["a comment in place of code", "owns\", typeof(int))]", "owns\")] // typeof(int))]"],
    ["a bare &", "short and clear", "short & clear"],
    ["an entity XML does not know", "short and clear", "short&nbsp;and clear"],
    ["a stray closing tag", "short and clear", "short </remarks> and clear"],
    ["an unclosed tag", "short and clear", "<b>short and clear"],
    ["a bare <", "short and clear", "short < clear"],
    ["an attribute without quotes", "short and clear", "<b x=1>short</b> and clear"],
    ["a closing tag lost", "file, see <c>x</c>.</param>", "file, see <c>x</c>."],
  ];
  const before = read(cs.file);
  const r = applyEdits(dir, { [cs.file]: cs.snap }, cases.map(([, was, became], i) => ({ n: i + 1, file: cs.file, was, became })));
  const log = JSON.parse(readFileSync(r.log, "utf8")).edits;
  assert.deepEqual(log.map((e, i) => `${cases[i][0]}: ${e.status}`), cases.map(([name]) => `${name}: protect`));
  assert.equal(read(cs.file), before);
});

test("apply: C#: entities, escaped quotes, verbatim quotes, balanced tags and rewrapped /// lines are applied", () => {
  const dir = tmp();
  const cs = fileWith(dir, "A.cs", FORM_CS);
  const cases = [
    ["Returns the file that the caller owns now.\n    /// The answer", "Returns the file\n    /// that the caller\n    /// owns. The answer"],
    ["short and clear", "short &amp; <b>clear</b> &quot;now&quot; &#8212;"],
    ["The file that the caller owns\"", "The \\\"file\\\" the caller owns // now\""],
    ["The verbatim file", "The \"\"verbatim\"\" file"],
    ["The ID of the file", "The file ID, \"it's\" one"],
  ];
  const r = applyEdits(dir, { [cs.file]: cs.snap }, cases.map(([was, became], i) => ({ n: i + 1, file: cs.file, was, became })));
  assert.deepEqual(logStatuses(r.log), cases.map(() => "applied"), r.stdout);
});

test("apply: C#: a comment, a directive or a string of the code on a line of the text is not rewritten (protect)", () => {
  const dir = tmp();
  const cs = fileWith(dir, "A.cs", [
    "public class C",
    "{",
    "    [SwaggerResponse(200, \"The file in order one\", typeof(int))] // keep this note",
    "    [SwaggerResponse(400, \"The body in order two\", typeof(int))] /* keep block */",
    "    [SwaggerResponse(404, // keep inner",
    "        \"The file in order three\")]",
    "    [SwaggerResponse(409, \"The file in order four\")] [Route(\"api/keep\")]",
    "    [SwaggerResponse(410, \"The file in order five\", ContentTypes = new[] { @\"text/keep\" })]",
    "    [SwaggerResponse(423,",
    "#region keep region",
    "        \"The file in order six\")]",
    "#endregion",
    "    [Separator('k')] [SwaggerResponse(429, \"The file in order seven\")]",
    "    public int A;",
    "}",
    "",
  ].join("\n"));
  const kept = [
    ["a // comment", "// keep this note", "// drop this note"],
    ["a // comment with the text", "one\", typeof(int))] // keep this", "one now\", typeof(int))] // drop this"],
    ["a /* */ comment", "/* keep block */", "/* drop block */"],
    ["a comment inside the attribute", "// keep inner", "// drop inner"],
    ["a string of another attribute", "api/keep", "api/drop"],
    ["a string of a named argument", "text/keep", "text/drop"],
    ["a directive", "#region keep region", "#region drop region"],
    ["a character", "'k'", "'d'"],
  ];
  const texts = ["one", "two", "three", "four", "five", "six", "seven"].map((w) => [`the text ${w}`, `in order ${w}`, `number ${w}`]);
  const cases = [...kept, ...texts];
  const before = read(cs.file);
  const r = applyEdits(dir, { [cs.file]: cs.snap }, cases.map(([, was, became], i) => ({ n: i + 1, file: cs.file, was, became })));
  const log = JSON.parse(readFileSync(r.log, "utf8")).edits;
  assert.deepEqual(log.map((e, i) => `${cases[i][0]}: ${e.status}`), [...kept.map(([name]) => `${name}: protect`), ...texts.map(([name]) => `${name}: applied`)]);
  assert.equal(read(cs.file), texts.reduce((s, [, was, became]) => s.replace(was, became), before));
});

test("apply: C#: a comment that was not XML before the edit can still be edited, but not broken further", () => {
  const dir = tmp();
  const cs = fileWith(dir, "A.cs", "/// <summary>Reads R&D files in order to show them.</summary>\npublic int A;\n");
  const r = applyEdits(dir, { [cs.file]: cs.snap }, [
    { n: 1, file: cs.file, was: "in order to show", became: "to show" },
    { n: 2, file: cs.file, was: "to show them", became: "to show & sort them" },
  ]);
  assert.deepEqual(logStatuses(r.log), ["applied", "protect"]);
});

test("apply: HTML: an edit that leaves a tag open or adds a stray one is undone (protect)", () => {
  const dir = tmp();
  const html = fileWith(dir, "p.html", "<html><body>\n<p>Read <b>the guide</b> first, then open the room.\n<p>Share the link.</p>\n</body></html>\n");
  const r = applyEdits(dir, { [html.file]: html.snap }, [
    { n: 1, file: html.file, was: "the guide</b> first", became: "the guide first" },
    { n: 2, file: html.file, was: "open the room", became: "open</i> the room" },
    { n: 3, file: html.file, was: "open the room", became: "<em>open the room" },
    { n: 4, file: html.file, was: "<b>the guide</b> first", became: "the guide first" },
    { n: 5, file: html.file, was: "Share the link.", became: "Share the <em>link</em>." },
    { n: 6, file: html.file, was: "open the room", became: "open <a href=\"x>the room" },
  ]);
  assert.deepEqual(logStatuses(r.log), ["protect", "protect", "protect", "applied", "applied", "protect"]);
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
  assert.deepEqual(logStatuses(r.log), ["applied", "protect"]);
});

test("apply: HTML: every tag stays as it is, but for an alt text and a pair of plain emphasis", () => {
  const page = '<p>Read <a href="https://a.example/x?a=1&amp;b=2" title="Old guide">the guide</a> <span class="ui">now</span>, then stop.</p>\n';
  eachCase(".html", [
    ["an address", page, "a.example/x", "a.example/y", "protect"],
    ["another attribute", page, "Old guide", "New guide", "protect"],
    ["an attribute added", page, "<p>Read", "<p hidden>Read", "protect"],
    ["a space in a tag", page, 'class="ui"', 'class = "ui"', "protect"],
    ["an attribute of an emphasis", "<p>Read <b class=x>it</b> now.</p>\n", "class=x", "class=y", "protect"],
    ["a line break added", page, "then stop", "then<br>stop", "protect"],
    ["a pair of tags added", page, "then stop", "then <small>stop</small>", "protect"],
    ["a pair of emphasis added", page, "then stop", "then <STRONG>stop</STRONG>", "applied"],
    ["a pair of emphasis taken away", "<p>Read <i>it</i> now.</p>\n", "<i>it</i>", "it", "applied"],
    ["the words", page, "the guide", "the whole guide", "applied"],
    ["the words, CRLF", page.replaceAll("\n", "\r\n"), "then stop", "and then stop", "applied"],
  ]);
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

test("apply: a run that stops within a file calls none of its edits applied", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.html", "<html><body>\n<p>In order to change the room, open it.</p>\n<p>Stop here.</p>\n</body></html>\n");
  const source = read(a.file);
  // a page nested too deeply for the parser's own recursion
  const r = applyEdits(dir, { [a.file]: a.snap }, [
    { n: 1, file: a.file, was: "In order to change", became: "To change" },
    { n: 2, file: a.file, was: "Stop here", became: `Stop ${"<b>".repeat(100_000)}here` },
  ]);
  assert.equal(r.status, 2);
  assert.equal(read(a.file), source);
  assert.match(r.stdout, /#1 failed: the run stopped before the file was written/);
  assert.match(r.stdout, /#2 not reached/);
  assert.match(r.stdout, /Applied 0 of 2/);
});

test("apply: overlapping occurrences make was ambiguous", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", "Go ab ab ab now.\n");
  const r = applyEdits(dir, { [a.file]: a.snap }, [{ n: 1, file: a.file, was: "ab ab", became: "xy ab" }]);
  assert.deepEqual(logStatuses(r.log), ["ambiguous"]);
});

test("revert from another folder changes only the file apply edited, not one of the same name there", () => {
  const dir = tmp();
  const other = tmp();
  const source = "In order to change the room, open it.\n";
  const a = fileWith(dir, "doc.md", source);
  const editsPath = join(dir, "edits.json");
  writeFileSync(editsPath, JSON.stringify({ snapshots: { "doc.md": "doc.md.json" }, edits: [{ n: 1, file: "doc.md", was: "In order to change", became: "To change" }] }));
  assert.equal(run("edits.mjs", ["apply", "--edits=edits.json", "--log=applied.json"], { cwd: dir }).status, 0);
  const log = join(dir, "applied.json");
  const real = realpathSync.native(a.file);
  assert.equal(JSON.parse(read(log)).edits[0].file, real);
  assert.deepEqual(JSON.parse(read(log)).snapshots, { [real]: join(realpathSync.native(dir), "doc.md.json") });
  const same = join(other, "doc.md");
  writeFileSync(same, "To change the room, open it.\n");
  const r = run("edits.mjs", ["revert", `--log=${log}`], { cwd: other });
  assert.equal(r.status, 0, r.stderr);
  assert.equal(read(same), "To change the room, open it.\n");
  assert.equal(read(a.file), source);
});

test("one log, one file: applies from two folders record the same path, and one revert undoes both", () => {
  const dir = tmp();
  const source = "In order to change the room, the owner opens its settings.\n";
  const a = fileWith(dir, "doc.md", source);
  const log = join(dir, "applied.json");
  const editsPath = join(dir, "first.json");
  writeFileSync(editsPath, JSON.stringify({ snapshots: { "doc.md": a.snap }, edits: [{ n: 1, file: "doc.md", was: "In order to change", became: "To change" }] }));
  run("edits.mjs", ["apply", `--edits=${editsPath}`, `--log=${log}`], { cwd: dir });
  const spelled = process.platform === "win32" ? a.file.toUpperCase().replace(/\\/g, "/") : a.file;
  applyEdits(dir, { [spelled]: a.snap }, [{ n: 2, file: spelled, was: "opens its", became: "opens the" }], log);
  const { edits, snapshots } = JSON.parse(read(log));
  assert.deepEqual(edits.map((e) => e.status), ["applied", "applied"]);
  assert.equal(edits[0].file, edits[1].file);
  assert.equal(Object.keys(snapshots).length, 1);
  run("edits.mjs", ["revert", `--log=${log}`], { cwd: tmp() });
  assert.equal(read(a.file), source);
});

test("revert: an edit an older log names by a relative path is refused, the others are reverted, exit 2", () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", "To change the room, open it.\n");
  const b = fileWith(dir, "b.md", "To change the room, open it.\n");
  const log = join(dir, "applied.json");
  const edit = (n, file) => ({ n, file, was: "In order to change", became: "To change", status: "applied" });
  // "/a.md" on Windows has no drive: it depends on the current one, like a relative path
  const old = process.platform === "win32" ? ["a.md", a.file.replace(/^[A-Za-z]:/, "")] : ["a.md"];
  writeFileSync(log, JSON.stringify({ edits: [...old.map((f, i) => edit(i + 2, f)), edit(1, b.file)] }));
  const r = run("edits.mjs", ["revert", `--log=${log}`], { cwd: dir });
  assert.equal(r.status, 2);
  old.forEach((_, i) => assert.match(r.stdout, new RegExp(`#${i + 2} not reverted: .*not a full path`)));
  assert.match(r.stdout, /#1 reverted/);
  assert.equal(read(a.file), "To change the room, open it.\n");
  assert.equal(read(b.file), "In order to change the room, open it.\n");
  assert.deepEqual(JSON.parse(read(log)).edits.map((e) => !!e.reverted), [...old.map(() => false), true]);
});

test("revert: --only without numbers, or an argument that is not a flag, is a usage error and changes nothing", () => {
  const s = setup([{ was: "In order to change", became: "To change" }]);
  apply(s);
  const text = bytes(s.file);
  const log = bytes(s.log);
  for (const args of [["--only="], ["--only"], ["--only= "], ["--only=,"], ["--only=abc"], ["--only=1,"], ["--only=1,x"], ["--only=1.5"], ["--only=-1"], ["--only=1;2"], ["--only=1,", "2"], ["1"]]) {
    const r = run("edits.mjs", ["revert", `--log=${s.log}`, ...args]);
    assert.equal(r.status, 2, args.join(" "));
    assert.equal(bytes(s.file), text, args.join(" "));
    assert.equal(bytes(s.log), log, args.join(" "));
  }
  assert.match(run("edits.mjs", ["revert", `--log=${s.log}`, "--only=1, 7"]).stdout, /#7 not in the log[^]*#1 reverted/);
});

test("revert: a file that is gone or read-only is named and exits 2; the other files are reverted, its edit can be reverted later", () => {
  const dir = tmp();
  const source = "In order to change the room, open it.\n";
  const files = ["a.md", "b.md", "c.md"].map((name) => fileWith(dir, name, source));
  const r = applyEdits(dir, Object.fromEntries(files.map((f) => [f.file, f.snap])), files.map((f, i) => ({ n: i + 1, file: f.file, was: "In order to change", became: "To change" })));
  assert.deepEqual(logStatuses(r.log), ["applied", "applied", "applied"]);
  unlinkSync(files[0].file);
  chmodSync(files[1].file, 0o444);
  const reverted = () => JSON.parse(read(r.log)).edits.map((e) => !!e.reverted);
  try {
    const first = run("edits.mjs", ["revert", `--log=${r.log}`]);
    assert.equal(first.status, 2);
    assert.match(first.stdout, /#1 not reverted: .*ENOENT/);
    assert.match(first.stdout, /#2 not reverted: .*(EPERM|EACCES)/);
    assert.doesNotMatch(first.stdout, /#2 reverted/);
    assert.match(first.stdout, /#3 reverted/);
    assert.equal(read(files[2].file), source);
    assert.deepEqual(reverted(), [false, false, true]);
  } finally {
    chmodSync(files[1].file, 0o644);
  }
  writeFileSync(files[0].file, "To change the room, open it.\n");
  assert.equal(run("edits.mjs", ["revert", `--log=${r.log}`]).status, 0);
  assert.deepEqual(files.map((f) => read(f.file)), [source, source, source]);
  assert.deepEqual(reverted(), [true, true, true]);
});

// As many edits as there are parallel runs, each in a paragraph of its own; the long text keeps a run
// between its read and its write long enough for the others to get in.
const RUNS = 6;
const longText = Array.from({ length: RUNS }, (_, i) => `In order to change room ${i}, open it and read all of its settings first.\n\n`).join("") + "The room keeps the files of a team and shows them to its members.\n\n".repeat(1500);

test("parallel applies and reverts of one file with different logs lose no edit", async () => {
  const dir = tmp();
  const a = fileWith(dir, "a.md", longText);
  const jobs = Array.from({ length: RUNS }, (_, i) => {
    const edits = join(dir, `edits-${i}.json`);
    writeFileSync(edits, JSON.stringify({ snapshots: { [a.file]: a.snap }, edits: [{ n: 1, file: a.file, was: `In order to change room ${i},`, became: `To change room ${i},` }] }));
    return { edits, log: join(dir, `log-${i}.json`) };
  });
  const applied = await Promise.all(jobs.map((j) => start("edits.mjs", ["apply", `--edits=${j.edits}`, `--log=${j.log}`])));
  assert.deepEqual(applied.map((r) => r.status), jobs.map(() => 0), applied.map((r) => r.stderr).join(""));
  assert.deepEqual(jobs.flatMap((j) => logStatuses(j.log)), jobs.map(() => "applied"));
  assert.ok(read(a.file) === longText.replaceAll("In order to change", "To change"), "an edit is lost in the text");
  const back = await Promise.all(jobs.map((j) => start("edits.mjs", ["revert", `--log=${j.log}`])));
  assert.deepEqual(back.map((r) => r.status), jobs.map(() => 0), back.map((r) => r.stderr).join(""));
  assert.ok(read(a.file) === longText, "a revert is lost in the text");
});

test("parallel applies and reverts of different files with one log keep every edit in the log", async () => {
  const dir = tmp();
  const log = join(dir, "new", "applied.json");
  const files = Array.from({ length: RUNS }, (_, i) => {
    const f = fileWith(dir, `f${i}.md`, longText);
    const edits = join(dir, `edits-${i}.json`);
    writeFileSync(edits, JSON.stringify({ snapshots: { [f.file]: f.snap }, edits: [{ n: i, file: f.file, was: "In order to change room 0,", became: "To change room 0," }] }));
    return { ...f, edits };
  });
  await Promise.all(files.map((f) => start("edits.mjs", ["apply", `--edits=${f.edits}`, `--log=${log}`])));
  assert.deepEqual(JSON.parse(read(log)).edits.map((e) => e.n).sort(), files.map((_, i) => i));
  await Promise.all(files.map((_, i) => start("edits.mjs", ["revert", `--log=${log}`, `--only=${i}`])));
  assert.ok(JSON.parse(read(log)).edits.every((e) => e.reverted));
  assert.ok(files.every((f) => read(f.file) === longText));
});

test("a BOM: the first line is read without it, and CRLF, LF and the BOM of each format survive apply and revert", () => {
  const dir = tmp();
  const files = [
    fileWith(dir, "a.md", BOM + "# In order to start\r\n\r\nText.\r\n"),
    fileWith(dir, "a.txt", BOM + "In order to start, open the room.\n"),
    fileWith(dir, "A.cs", BOM + "/// <summary>In order to start.</summary>\r\npublic int A;\r\n"),
    fileWith(dir, "a.html", BOM + "<html><body><p>In order to start.</p></body></html>\n"),
  ];
  const before = files.map((f) => readFileSync(f.file));
  const r = applyEdits(dir, Object.fromEntries(files.map((f) => [f.file, f.snap])), files.map((f, i) => ({ n: i + 1, file: f.file, was: "In order to start", became: "To start" })));
  assert.deepEqual(logStatuses(r.log), files.map(() => "applied"));
  files.forEach((f, i) => assert.equal(read(f.file), before[i].toString("utf8").replace("In order to start", "To start")));
  // the first line is a heading, not a paragraph that starts with the BOM
  const map = join(dir, "map.json");
  run("measure.mjs", [files[0].file, "--no-tools", "--type=reference", `--map=${map}`]);
  assert.match(read(map), /"tag": ?"heading"/);
  assert.doesNotMatch(read(map), /\uFEFF/);
  run("edits.mjs", ["revert", `--log=${r.log}`]);
  files.forEach((f, i) => assert.ok(readFileSync(f.file).equals(before[i])));
});

test("apply: escapes: a rewrite writes them as the source does, and its text reads back without them", () => {
  const dir = tmp();
  const md = fileWith(dir, "a.md", "In order to match a \\*star\\* or a \\_line\\_, read R&amp;D notes.\n");
  const cs = fileWith(dir, "A.cs", '/// <summary>Reads R&amp;D files in order to show them.</summary>\n[SwaggerResponse(200, "The \\"live\\" file\\tin order to read", typeof(int))]\npublic int A;\n');
  const r = applyEdits(dir, { [md.file]: md.snap, [cs.file]: cs.snap }, [
    { n: 1, file: md.file, was: "In order to match a \\*star\\*", became: "To match a \\*star\\*" },
    { n: 2, file: cs.file, was: "R&amp;D files in order to show", became: "R&amp;D files to show" },
    { n: 3, file: cs.file, was: 'The \\"live\\" file\\tin order to read', became: 'The \\"live\\" file\\tto read' },
    // the text of the plain view, without the escapes, is not in the source
    { n: 4, file: md.file, was: "a *star*", became: "the *star*" },
  ]);
  assert.deepEqual(logStatuses(r.log), ["applied", "not-found", "applied", "applied"]);
  const view = (f) => {
    const text = join(dir, "text.txt");
    run("measure.mjs", [f.file, "--no-tools", "--type=reference", `--text=${text}`]);
    return read(text);
  };
  assert.match(view(md), /\[p\] To match a \*star\* or a _line_, read R&D notes\./);
  assert.match(view(cs), /\[summary\] Reads R&D files to show them\./);
  assert.match(view(cs), /\[response 200\] The "live" file to read/);
});

test("apply: Markdown: an edit that changes the nesting of a list item or of its paragraph, or a quote, is undone (protect); a rewrapped line is applied", () => {
  const dir = tmp();
  const md = fileWith(dir, "a.md", [
    "- Outer item",
    "  - Deep item with a tail",
    "",
    "    The deep item goes on.",
    "- Next item",
    "",
    "> Quoted words here.",
    "",
    "> - Quoted item one",
    "> - Quoted item two",
    "",
    "> > Quoted twice.",
    "",
    "- A long item that wraps",
    "  over two lines.",
    "",
  ].join("\n"));
  const cases = [
    ["  - Deep item", "- Deep item", "protect"],
    ["- Next item", "  - Next item", "protect"],
    ["    The deep item goes", "  The deep item goes", "protect"],
    ["> Quoted words", "Quoted words", "protect"],
    ["> - Quoted item two", "- Quoted item two", "protect"],
    ["> > Quoted twice", "> Quoted twice", "protect"],
    ["- Outer item", "> - Outer item", "protect"],
    ["wraps\n  over two", "wraps over\n    two", "applied"],
    ["with a tail", "with\n    a tail", "applied"],
  ];
  const r = applyEdits(dir, { [md.file]: md.snap }, cases.map(([was, became], i) => ({ n: i + 1, file: md.file, was, became })));
  assert.deepEqual(logStatuses(r.log), cases.map((c) => c[2]), r.stdout);
});

test("apply: an edit that breaks an entity, adds a script or a style, or hides words in a comment is undone (protect)", () => {
  const dir = tmp();
  const statusesOf = (name, source, cases) => {
    const f = fileWith(dir, name, source);
    const r = applyEdits(dir, { [f.file]: f.snap }, cases.map(([was, became], i) => ({ n: i + 1, file: f.file, was, became })), join(dir, `${name}.log`));
    assert.deepEqual(logStatuses(r.log), cases.map((c) => c[2]), `${name}\n${r.stdout}`);
  };
  statusesOf("p.html", "<html><body>\n<p>Open&nbsp;the room now, R&amp;D has it. <!-- a note --> The end is near.</p>\n</body></html>\n", [
    ["Open&nbsp;the", "Open&nbs;the", "protect"],
    ["Open&nbsp;the", "Open&nbspthe", "protect"],
    ["Open&nbsp;the", "Open&nbsp the", "protect"],
    ["R&amp;D", "R&#99999999;D", "protect"],
    ["the room now", "the room <script>x()</script>now", "protect"],
    ["the room now", "the room <style>p{}</style>now", "protect"],
    ["the room now", "the room <!-- now -->", "protect"],
    ["<!-- a note --> The end", "<!-- a note The end -->", "protect"],
    ["<!-- a note -->", "", "rejected"],
    [" <!-- a note --> The", " The", "protect"],
    ["Open&nbsp;the", "Open the", "applied"],
    ["The end is", "The end &copy; &#8212; is", "applied"],
  ]);
  statusesOf("a.md", "Open&nbsp;the room now. See `<!--` and `<script>` in the guide.\n\nThe next words stay.\n", [
    ["Open&nbsp;the", "Open&nbs;the", "protect"],
    ["the room now", "the room <!-- now -->", "protect"],
    ["The next words stay", "<!-- The next words --> Stay", "protect"],
    ["The next words stay", "The next <script src=\"x\"></script> words stay", "protect"],
    ["The next words stay", "The next <style media=\"x\">p{}</style> words stay", "protect"],
    ["The next words stay", "The next\n<div hidden>\nwords stay", "protect"],
    ["The next words stay", "The R&D words stay", "applied"],
  ]);
  statusesOf("A.cs", FORM_CS, [
    ["short and clear", "short <!-- and clear -->", "protect"],
    ["short and clear", "short <?and clear?>", "protect"],
    ["short and clear", "short <script>and</script> clear", "protect"],
    ["The verbatim file", "The <!-- verbatim --> file", "protect"],
    ["The verbatim file", "The <script>x</script> file", "protect"],
    ["short and clear", "clear and short", "applied"],
  ]);
});

test("apply: an & that is no character reference is text, with a semicolon after its word too; a reference that breaks is undone (protect)", () => {
  const dir = tmp();
  const cases = [
    ["AT&T, then", "AT&T; then", "applied"],
    ["the R&D team, and", "the R&D; and", "applied"],
    ["Open&nbsp;the", "Open&nbs;the", "protect"],
    ["Q&amp;A", "Q&ampl;A", "protect"],
    ["See the list", "See &#0; the list", "protect"],
    ["line&#160;two", "line&#16;two", "protect"],
    // names the skill does not list
    ["the &alpha; mark", "the &alpa; mark", "protect"],
    ["the &Omega; sign", "the &Omga; sign", "protect"],
    ["the &alpha; mark is", "the &alpha; mark was", "applied"],
    ["the &Omega; sign", "the sign", "applied"],
  ];
  const text = "Ask AT&T, then the R&D team, and go. Open&nbsp;the Q&amp;A page. See the list. On line&#160;two the &alpha; mark is next to the &Omega; sign.";
  for (const [name, source] of [["a.md", `${text}\n`], ["p.html", `<html><body>\n<p>${text}</p>\n</body></html>\n`]]) {
    const f = fileWith(dir, name, source);
    const r = applyEdits(dir, { [f.file]: f.snap }, cases.map(([was, became], i) => ({ n: i + 1, file: f.file, was, became })), join(dir, `${name}.log`));
    assert.deepEqual(logStatuses(r.log), cases.map((c) => c[2]), `${name}\n${r.stdout}`);
  }
});

const undo = (s, ...args) => run("edits.mjs", ["revert", `--log=${s.log}`, ...args]);
const undone = (s) => JSON.parse(read(s.log)).edits.map((e) => !!e.reverted);

test("revert: a place that has its old text back is left as it is and counts as reverted", () => {
  // [source, was, became]: the new text is part of the old one, at its start, middle and end
  for (const [source, was, became] of [
    ["The call is a very good one.\n", "very good one", "good one"],
    ["In order to change the room, open it.\n", "In order to change", "to change"],
    ["Open the room now, please, and go.\n", "room now, please, and", "room"],
    ["Open the room at once, now.\n", "the room at once, now", "at once"],
  ]) {
    const s = setup([{ was, became }], { source });
    apply(s);
    assert.deepEqual(statuses(s), ["applied"], was);
    writeFileSync(s.file, BOM + source); // undone by hand
    const r = undo(s);
    assert.equal(r.status, 0, was);
    assert.match(r.stdout, /#1 already back/, was);
    assert.equal(bytes(s.file), BOM + source, was);
    assert.deepEqual(undone(s), [true], was);
    assert.match(undo(s, "--only=1").stdout, /#1 already reverted/);
    assert.equal(bytes(s.file), BOM + source, was);
  }
});

test("revert: a deletion whose neighbours read like the old text is still reverted", () => {
  for (const [source, was, became] of [
    ["It is a very very good room.\n", "very very good", "very good"],
    ["It is very very good.\n", "very good", "good"],
    ["The the the room is open.\n", "The the the room", "The the room"],
    ["a b a b a b c\n", "b a b c", "b c"],
  ]) {
    const s = setup([{ was, became }], { source });
    apply(s);
    assert.deepEqual(statuses(s), ["applied"], was);
    assert.match(undo(s).stdout, /#1 reverted/, was);
    assert.equal(bytes(s.file), BOM + source, was);
    // the same in a longer text, with words of someone else before and after it
    const longer = `So we can say this: ${source.trimEnd()} And that is all of it.\n`;
    const t = setup([{ was, became }], { source: longer });
    apply(t);
    writeFileSync(t.file, bytes(t.file).replace(BOM, `${BOM}New words. `).trimEnd() + " More words.\n");
    assert.match(undo(t).stdout, /#1 reverted/, was);
    assert.equal(bytes(t.file), `${BOM}New words. ${longer.trimEnd()} More words.\n`, was);
  }
});

const THREE = "The call is a very good one. It is really quite fast now. The room is a rather big one.\n";
const THREE_EDITS = [
  { was: "very good one", became: "good one" },
  { was: "really quite fast", became: "fast" },
  { was: "rather big one", became: "big one" },
];

test("revert: apply cut short after the log and before the file: nothing is inserted twice, for all edits and for one", () => {
  for (const args of [[], ["--only=2"], ["--only=3"]]) {
    const s = setup(THREE_EDITS, { source: THREE });
    apply(s);
    writeFileSync(s.file, BOM + THREE);
    const r = undo(s, ...args);
    assert.equal(r.status, 0);
    assert.equal(bytes(s.file), BOM + THREE);
    assert.deepEqual(undone(s), [1, 2, 3].map((n) => !args.length || args[0] === `--only=${n}`), r.stdout);
  }
});

test("revert: revert cut short after the file and before the log: the next one inserts nothing twice", () => {
  for (const args of [[], ["--only=2"], ["--only=1,3"]]) {
    const s = setup(THREE_EDITS, { source: THREE });
    apply(s);
    // what the log holds when the file is written: read-only, so the write after the file fails
    const applied = JSON.parse(read(s.log));
    const text = bytes(s.file);
    undo(s, ...args);
    const reverted = bytes(s.file);
    const log = JSON.parse(read(s.log));
    log.edits.forEach((e, i) => { if (e.reverted) log.edits[i] = applied.edits[i]; });
    writeFileSync(s.log, JSON.stringify(log));
    undo(s, ...args);
    assert.equal(bytes(s.file), reverted, args.join());
    // and a revert of all still ends at the first text
    undo(s);
    assert.equal(bytes(s.file), BOM + THREE, args.join());
    assert.notEqual(text, reverted);
  }
});

test("revert: several edits of one place in a row are undone from any state between them", () => {
  const source = "The call is a very very good one today.\n";
  const edits = [
    { was: "very very good one", became: "very good one" },
    { was: "a very good one", became: "a good one" },
    { was: "good one today", became: "one today" },
  ];
  const s = setup(edits, { source });
  apply(s);
  assert.deepEqual(statuses(s), ["applied", "applied", "applied"]);
  assert.match(bytes(s.file), /is a one today/);
  const log = read(s.log);
  for (const state of ["a one today", "a good one today", "a very good one today", "a very very good one today"]) {
    writeFileSync(s.file, `${BOM}The call is ${state}.\n`);
    writeFileSync(s.log, log);
    undo(s);
    assert.equal(bytes(s.file), BOM + source, state);
    assert.deepEqual(undone(s), [true, true, true], state);
  }
});

test("revert: the old text at another place is not taken for this place", () => {
  const source = "The call is a very good one.\n\nThe room stays.\n";
  const s = setup([{ was: "very good one", became: "good one" }], { source });
  apply(s);
  // the place was rewritten, and the old text was written elsewhere
  const other = `${BOM}The call is fine.\n\nThe room is a very good one, it stays.\n`;
  writeFileSync(s.file, other);
  const r = undo(s);
  assert.equal(r.status, 0);
  assert.match(r.stdout, /#1 not reverted: the text next to its place changed/);
  assert.equal(bytes(s.file), other);
  assert.deepEqual(undone(s), [false]);
  // the old text is back at its place, and the new one was written elsewhere
  const back = `${BOM}The call is a very good one.\n\nThe room stays, a good one.\n`;
  writeFileSync(s.file, back);
  assert.match(undo(s).stdout, /#1 already back/);
  assert.equal(bytes(s.file), back);
});

test("revert: a log of an earlier version, without the place of its edits, inserts nothing twice", () => {
  const source = "The call is a very good one.\n";
  const s = setup([{ was: "very good one", became: "good one" }], { source });
  apply(s);
  const log = JSON.parse(read(s.log));
  const { n, file, was, became, status } = log.edits[0];
  const old = JSON.stringify({ ...log, edits: [{ n, file, was, became, status }] });
  writeFileSync(s.log, old);
  undo(s);
  assert.equal(bytes(s.file), BOM + source);
  writeFileSync(s.log, old);
  assert.match(undo(s).stdout, /#1 not reverted/);
  assert.equal(bytes(s.file), BOM + source);
});

// Another edits.json for a file that has edits in the log already: a new snapshot, the same log.
function applyMore(s, edits) {
  const snap = join(s.dir, `more-${edits.map((e) => e.n).join("-")}-${Math.random().toString(36).slice(2)}.json`);
  assert.equal(run("measure.mjs", [s.file, "--no-tools", `--json=${snap}`]).status, 0);
  writeFileSync(s.editsPath, JSON.stringify({ snapshots: { [s.file]: snap }, edits: edits.map((e) => ({ file: s.file, ...e })) }));
  assert.match(apply(s).stdout, new RegExp(`Applied ${edits.length} of ${edits.length}`));
}

test("revert: an edit reverted and applied again, then its neighbour reverted alone: the last revert takes it back, not \"already back\"", () => {
  for (const eol of ["\n", "\r\n"]) {
    const source = ["First we utilize the key.", "", "Second we perform a check of it.", ""].join(eol);
    const s = setup([{ was: "utilize the key", became: "use the key" }, { was: "perform a check of", became: "check" }], { source });
    apply(s);
    undo(s, "--only=1");
    applyMore(s, [{ n: 1, was: "utilize the key", became: "use the key" }]);
    assert.match(undo(s, "--only=2").stdout, /#2 reverted/);
    assert.ok(bytes(s.file).includes("we use the key.") && bytes(s.file).includes("perform a check of"));
    assert.match(undo(s).stdout, /#1 reverted/);
    assert.equal(bytes(s.file), BOM + source);
  }
});

const TWO_KEYS = "Admins use the key daily and rotate it.\n\nUsers can utilize the key to sign in.\n";
const TWO_KEYS_EDITS = [{ was: "use the key daily", became: "need it daily" }, { was: "utilize the key", became: "use the key" }];

test("revert: the new text of an edit at another place is not taken for its place, on a second revert either", () => {
  const s = setup(TWO_KEYS_EDITS, { source: TWO_KEYS });
  apply(s);
  writeFileSync(s.file, bytes(s.file).replace("can use the key", "can apply this key"));
  const expected = BOM + TWO_KEYS.replace("utilize the key", "apply this key");
  for (let k = 0; k < 2; k++) {
    assert.match(undo(s).stdout, /#2 not reverted/);
    assert.equal(bytes(s.file), expected);
    assert.deepEqual(undone(s), [true, false]);
  }
  // the place rewritten, and its new text written in another paragraph
  const d = setup([{ was: "utilize", became: "use" }], { source: "You can utilize the API here.\n\nThe second paragraph is short.\n" });
  apply(d);
  const other = `${BOM}You can call the API here.\n\nThe second paragraph is short, and people use it.\n`;
  writeFileSync(d.file, other);
  assert.match(undo(d).stdout, /#1 not reverted/);
  assert.equal(bytes(d.file), other);
});

test("revert: a paragraph copied by hand with the edit in it leaves two places, and neither is changed", () => {
  const paragraph = "First we utilize the key to open the room, then we close it again.\n";
  const s = setup([{ was: "utilize the key", became: "use the key" }], { source: `${paragraph}\nThe last paragraph is short.\n` });
  apply(s);
  const copied = `${bytes(s.file)}\n${paragraph.replace("utilize", "use")}`;
  writeFileSync(s.file, copied);
  assert.match(undo(s).stdout, /#1 not reverted: the text around it fits 2 places/);
  assert.equal(bytes(s.file), copied);
  assert.deepEqual(undone(s), [false]);
});

test("revert --only: an edit whose text a later edit rewrote is refused by its number; a revert of all still undoes both", () => {
  const source = "You utilize the key now.\n\nThey employ the key later.\n";
  const s = setup([{ was: "utilize the key", became: "use the key" }], { source });
  apply(s);
  applyMore(s, [{ n: 2, was: "use the key", became: "take the key" }, { n: 3, was: "employ the key", became: "use the key" }]);
  const before = bytes(s.file);
  assert.match(undo(s, "--only=1").stdout, /#1 not reverted: a later edit, #2, changed its text/);
  assert.equal(bytes(s.file), before);
  undo(s);
  assert.equal(bytes(s.file), BOM + source);
  assert.deepEqual(undone(s), [true, true, true]);
});

test("revert by parts: a new text that is in the file twice after the first part is found at its own place", () => {
  const s = setup(TWO_KEYS_EDITS, { source: TWO_KEYS });
  apply(s);
  assert.match(undo(s, "--only=1").stdout, /#1 reverted/);
  assert.match(undo(s).stdout, /#2 reverted/);
  assert.equal(bytes(s.file), BOM + TWO_KEYS);
});

test("revert: a change by hand 16 characters from the place leaves it certain, a nearer one does not", () => {
  const source = "The first words of a long line, then we utilize the key 0123456789abcd and go on to the end of it.\n".replace("0123456789abcd", "abcdefghijklmn");
  for (const [kept, certain] of [[16, true], [15, false]]) {
    const s = setup([{ was: "utilize the key", became: "use the key" }], { source });
    apply(s);
    const at = bytes(s.file).indexOf("use the key") + "use the key".length + kept;
    const changed = `${bytes(s.file).slice(0, at)}#${bytes(s.file).slice(at + 1)}`;
    writeFileSync(s.file, changed);
    assert.match(undo(s).stdout, certain ? /#1 reverted/ : /#1 not reverted: the text next to its place changed/, `${kept}`);
    assert.equal(bytes(s.file), certain ? changed.replace("use the key", "utilize the key") : changed, `${kept}`);
  }
});

test("revert: a file saved with the other line breaks is still reverted, with the breaks it has now", () => {
  const source = "First we perform a check\nof the key here.\n\nThe second paragraph is short.\n";
  const s = setup([{ was: "perform a check\nof the key", became: "check\nthe key" }], { source });
  apply(s);
  writeFileSync(s.file, bytes(s.file).replaceAll("\n", "\r\n"));
  assert.match(undo(s).stdout, /#1 reverted/);
  assert.equal(bytes(s.file), BOM + source.replaceAll("\n", "\r\n"));
});

// Each case: [name, source, was, became, status]; every one on a file of its own.
function eachCase(ext, cases) {
  const dir = tmp();
  const files = cases.map(([, source], i) => fileWith(dir, `case${i}${ext}`, source));
  const r = applyEdits(dir, Object.fromEntries(files.map((f) => [f.file, f.snap])), cases.map(([, , was, became], i) => ({ n: i + 1, file: files[i].file, was, became })));
  const log = JSON.parse(readFileSync(r.log, "utf8")).edits;
  assert.deepEqual(log.map((e, i) => `${cases[i][0]}: ${e.status}`), cases.map(([name, , , , status]) => `${name}: ${status}`), r.stdout);
}

test("apply: a number is guarded with its sign and all its parts", () => {
  const cs = "/// <summary>The limit is -1 for no limit.</summary>\npublic int A;\n";
  eachCase(".cs", [["C#: a sign lost", cs, "is -1 for", "is 1 for", "protect"], ["C#: the words around it", cs, "is -1 for no limit", "is -1 when there is no limit", "applied"]]);
  const md = "The limit is \u22125 in version 4.1.0, for 10-20 rooms.\n";
  eachCase(".md", [
    ["a minus sign lost", md, "is \u22125 in", "is 5 in", "protect"],
    ["a hyphen as the sign lost", "The limit is -1 here.\n", "is -1 here", "is 1 here", "protect"],
    ["a sign added", "The limit is 1 here.\n", "is 1 here", "is -1 here", "protect"],
    ["a part of a version split off", md, "4.1.0", "4.1 0", "protect"],
    ["a dot of a version lost", md, "4.1.0", "4.10", "protect"],
    ["the hyphen of a range is no sign", md, "10-20 rooms", "10 to 20 rooms", "applied"],
  ]);
});

test("apply: Markdown: the address of every form of a link is guarded (protect), its words are not", () => {
  const forms = [
    ["parentheses in the address", "See [x](https://e.com/a(v=vs.85).aspx) for more.\n", ".aspx", ".html"],
    ["brackets in the text", "See [a [b] c](#sec) for more.\n", "#sec", "#other"],
    ["a title in single quotes", "See [a](#sec 'T') for more.\n", "#sec", "#other"],
    ["a title in parentheses", "See [a](#sec (T)) for more.\n", "#sec", "#other"],
    ["an address in angle brackets", "See [a](<#my sec>) for more.\n", "#my sec", "#my other"],
    ["an image with a title in single quotes", "See ![a](i.png 'T') for more.\n", "i.png", "j.png"],
    ["a label alone", "See [guide] for more.\n\n[guide]: https://e.com/g\n", "See [guide] for", "See the guide for"],
    ["a label with empty brackets", "See [guide][] for more.\n\n[guide]: https://e.com/g\n", "See [guide][] for", "See the guide for"],
    ["an <a href>", "See <a href=\"https://e.com/g\">it</a> for more.\n", "e.com/g", "e.com/h"],
    ["an <img src>", "See <img src='i.png'> for more.\n", "i.png", "j.png"],
  ];
  eachCase(".md", forms.map((f) => [...f, "protect"]));
  eachCase(".md", forms.map(([name, source]) => [name, source, " for more", " for the rest", "applied"]));
  // brackets with no definition are text, and what stands in them is still read
  eachCase(".md", [
    ["brackets without a definition", "See [the guide] for more.\n", "[the guide]", "the guide", "applied"],
    ["a code span in such brackets", "See [the `a` guide] for more.\n", "`a`", "`b`", "protect"],
  ]);
});

test("apply: Markdown: a script or a style of several lines is no text, with blank lines in it too", () => {
  const script = "Text one.\n\n<script>\nlet a = go;\n\nlet b = go;\n</script>\n\nText two.\n";
  eachCase(".md", [
    ["a line of a script", script, "let a = go", "let a = stop", "outside"],
    ["a line of it after a blank one", script, "let b = go", "let b = stop", "outside"],
    ["the text after it", script, "Text two", "The text two", "applied"],
    ["a style", "Text one.\n\n<style media=\"x\">\np { color: red }\n</style>\n", "color: red", "color: blue", "outside"],
    ["a script in a list item", "- Item one.\n\n  <script>\n  let a = go;\n  </script>\n", "let a = go", "let a = stop", "outside"],
    ["a script that starts an item", "- <script>\n  let a = go;\n  </script>\n- Item two.\n", "let a = go", "let a = stop", "outside"],
    ["a script inside a sentence", "Text <script>go()</script> one.\n", "go()", "stop()", "protect"],
    ["a comment inside a sentence, on two lines", "Text <!-- a\nhidden --> one.\n", "hidden", "shown", "protect"],
    ["a comment that starts an item", "- <!-- hidden\n\n  old words -->\n- Item two.\n", "old words", "new words", "outside"],
    // formats.md names these three as text
    ["a script in a line, after a blank line", "Text <script>\nlet a = 1;\n\nlet b = c;\n</script> end.\n", "let b = c", "let d = c", "applied"],
    ["a comment in a line, after a blank line", "Text <!-- a\n\nhidden words --> after.\n", "hidden words", "shown words", "applied"],
    ["the words of an <svg>", "Text one.\n\n<svg>\n<text>old words</text>\n</svg>\n", "old words", "new words", "applied"],
    ["a script no tag closes", "Text one.\n\n<script>\nlet a = go;\n", "let a = go", "let a = stop", "outside"],
  ]);
});

test("apply: the markup of a protected token is guarded with it", () => {
  const cs = (words) => `/// <remarks>Pass ${words} here.</remarks>\npublic int A;\n`;
  eachCase(".cs", [
    ["<paramref> to <c>", cs("<paramref name=\"id\"/>"), "<paramref name=\"id\"/>", "<c>id</c>", "protect"],
    ["<see cref> to <c>", cs("<see cref=\"T:A.B\"/>"), "<see cref=\"T:A.B\"/>", "<c>A.B</c>", "protect"],
    ["the prefix of a cref", cs("<see cref=\"T:A.B\"/>"), "\"T:A.B\"", "\"M:A.B\"", "protect"],
    ["langword to cref", cs("<see langword=\"null\"/>"), "langword=", "cref=", "protect"],
    ["the words inside a <see cref>", cs("<see cref=\"B\">the room</see>"), "the room", "the file", "protect"],
    ["the address of an <a>", cs("<a href=\"https://e.com/g\">it</a>"), "e.com/g", "e.com/h", "protect"],
    ["the words around", cs("<paramref name=\"id\"/>"), "Pass <paramref name=\"id\"/> here", "Give <paramref name=\"id\"/> here", "applied"],
  ]);
  eachCase(".md", [
    ["the backticks of a path", "Read `a/b/c.md` first.\n", "`a/b/c.md`", "a/b/c.md", "protect"],
    ["the angle brackets of an address", "Read <https://e.com/g> first.\n", "<https://e.com/g>", "https://e.com/g", "protect"],
  ]);
});

test("apply: C#: a raw literal that no longer compiles and an operator that falls apart are undone (protect)", () => {
  const raw = "[SwaggerResponse(200, \"\"\"The raw file\"\"\")]\npublic int A;\n";
  const lines = "[SwaggerResponse(200, \"\"\"\n    The raw file\n    is here\n    \"\"\")]\npublic int A;\n";
  const code = "[SwaggerResponse(200, \"The file\", X = 1 >= 0, Y = 1.5)]\npublic int A;\n";
  eachCase(".cs", [
    ["a quote next to the closing ones", raw, "raw file", "raw \"file\"", "protect"],
    ["a quote inside", raw, "The raw file", "The \"raw\" file", "applied"],
    ["text on the closing line", lines, "is here\n    \"\"\"", "is here\"\"\"", "protect"],
    ["a line left of the closing quotes", lines, "    is here", "  is here", "protect"],
    ["the words of a line", lines, "is here", "is there", "applied"],
    ["an operator", code, "1 >= 0", "1 > = 0", "protect"],
    ["a number of the code", code, "1.5", "1 .5", "protect"],
    ["the text next to them", code, "The file\"", "The room\"", "applied"],
  ]);
});

// One write of the script stops half way (broken-writes.mjs).
const broken = (at, how, more = {}) => ({ env: { ...process.env, NODE_OPTIONS: `--import=${new URL("broken-writes.mjs", import.meta.url).href}`, BREAK_AT: at, BREAK_HOW: how, ...more } });
const FILLER = { was: "In order to change", became: "To change" };

test("a disk that fills up while the text is written leaves the whole old text, on apply and on revert", () => {
  const s = setup([FILLER]);
  const source = bytes(s.file);
  const args = ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`];
  assert.equal(run("edits.mjs", args, broken("doc.md", "full")).status, 2);
  assert.equal(bytes(s.file), source);
  assert.deepEqual(statuses(s), ["failed"]);
  assert.deepEqual(readdirSync(s.dir).sort(), ["applied.json", "before.json", "doc.md", "edits.json"]);

  assert.equal(apply(s).status, 0);
  const applied = bytes(s.file);
  assert.equal(run("edits.mjs", ["revert", `--log=${s.log}`], broken("doc.md", "full")).status, 2);
  assert.equal(bytes(s.file), applied);
  assert.equal(undo(s).status, 0);
  assert.equal(bytes(s.file), source);
});

test("a disk that fills up while the log is written leaves the whole old log, on apply and on revert", () => {
  const s = setup([FILLER]);
  const source = bytes(s.file);
  assert.equal(apply(s).status, 0);
  const log = read(s.log);
  const applied = bytes(s.file);
  // a second apply to the same log
  const snap = join(s.dir, "second.json");
  assert.equal(run("measure.mjs", [s.file, "--no-tools", `--json=${snap}`]).status, 0);
  const second = join(s.dir, "edits2.json");
  writeFileSync(second, JSON.stringify({ snapshots: { [s.file]: snap }, edits: [{ n: 2, file: s.file, was: "The room is the room.", became: "A room is a room." }] }));
  assert.equal(run("edits.mjs", ["apply", `--edits=${second}`, `--log=${s.log}`], broken("applied.json", "full")).status, 2);
  assert.equal(read(s.log), log);
  assert.equal(bytes(s.file), applied);

  assert.equal(run("edits.mjs", ["revert", `--log=${s.log}`], broken("applied.json", "full")).status, 2);
  assert.equal(read(s.log), log);
  assert.equal(undo(s).status, 0);
  assert.equal(bytes(s.file), source);
});

test("apply: the log names an edit before the text is written", () => {
  const s = setup([FILLER]);
  const source = bytes(s.file);
  assert.equal(run("edits.mjs", ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`], broken("doc.md", "kill")).status, 9);
  assert.deepEqual(statuses(s), ["applied"]);
  assert.equal(undo(s).status, 0);
  assert.equal(bytes(s.file), source);
});

test("revert: the log names what is reverted after each file, before the next one is written", () => {
  const dir = tmp();
  const files = ["one.md", "two.md"].map((name) => fileWith(dir, name, "In order to change the room, open it.\n"));
  const r = applyEdits(dir, Object.fromEntries(files.map((f) => [f.file, f.snap])), files.map((f, i) => ({ n: i + 1, file: f.file, ...FILLER })));
  assert.equal(run("edits.mjs", ["revert", `--log=${r.log}`], broken("two.md", "kill")).status, 9);
  assert.deepEqual(JSON.parse(read(r.log)).edits.map((e) => !!e.reverted), [true, false]);
});

test("a save made by hand during the run is kept, on apply and on revert", () => {
  const s = setup([FILLER]);
  const source = bytes(s.file);
  const args = ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`];
  const r = run("edits.mjs", args, broken("doc.md", "edit", { BREAK_FILE: s.file }));
  assert.equal(r.status, 2);
  assert.match(r.stdout, /#1 failed.*changed during the run/);
  assert.equal(bytes(s.file), source + "Saved by hand.\n");
  assert.deepEqual(statuses(s), ["failed"]);

  const t = setup([FILLER]);
  assert.equal(apply(t).status, 0);
  const applied = bytes(t.file);
  const u = run("edits.mjs", ["revert", `--log=${t.log}`], broken("doc.md", "edit", { BREAK_FILE: t.file }));
  assert.equal(u.status, 2);
  assert.match(u.stdout, /#1 not reverted.*changed during the run/);
  assert.equal(bytes(t.file), applied + "Saved by hand.\n");
  assert.equal(undo(t).status, 0);
  assert.ok(bytes(t.file).includes("In order to change") && bytes(t.file).endsWith("Saved by hand.\n"));
});

test("apply: a file that cannot be written does not stop the others, and every status is printed", () => {
  const dir = tmp();
  const files = ["one.md", "two.md", "three.md"].map((name) => fileWith(dir, name, "In order to change the room, open it.\n"));
  const editsPath = join(dir, "edits.json");
  const log = join(dir, "applied.json");
  writeFileSync(editsPath, JSON.stringify({ snapshots: Object.fromEntries(files.map((f) => [f.file, f.snap])), edits: files.map((f, i) => ({ n: i + 1, file: f.file, ...FILLER })) }));
  const r = run("edits.mjs", ["apply", `--edits=${editsPath}`, `--log=${log}`], broken("two.md", "full"));
  assert.equal(r.status, 2);
  assert.deepEqual(logStatuses(log), ["applied", "failed", "applied"]);
  assert.match(r.stdout, /#1 applied[\s\S]*#2 failed[\s\S]*#3 applied[\s\S]*Applied 2 of 3/);
  assert.deepEqual(files.map((f) => read(f.file).startsWith("To change")), [true, false, true]);
});

test("the first error is the one reported when what follows it fails too", () => {
  // the write of the text fails, then the removal of the temporary file
  const s = setup([FILLER]);
  const args = ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`];
  run("edits.mjs", args, broken("doc.md", "full", { BREAK_RM: "1" }));
  assert.match(JSON.parse(read(s.log)).edits[0].detail, /ENOSPC/);
  // the disk is full from the second write on: the text, then the log
  const t = setup([FILLER]);
  const source = bytes(t.file);
  const r = run("edits.mjs", ["apply", `--edits=${t.editsPath}`, `--log=${t.log}`], broken(".tmp", "full", { BREAK_FROM: "2" }));
  assert.equal(r.status, 2);
  assert.match(r.stderr, /writing .*doc\.md failed: ENOSPC.*the log/);
  assert.equal(bytes(t.file), source);
});

test("apply: an edit without a whole number, or with the number of another one, is a usage error", () => {
  for (const n of [undefined, "1", 1.5, null, -1]) {
    const s = setup([{ ...FILLER, n }]);
    const source = bytes(s.file);
    const r = apply(s);
    assert.equal(r.status, 2, String(n));
    assert.match(r.stderr, /number/);
    assert.equal(bytes(s.file), source);
  }
  const t = setup([FILLER, { was: "The room is the room.", became: "A room is a room.", n: 1 }]);
  const before = bytes(t.file);
  const twice = apply(t);
  assert.equal(twice.status, 2);
  assert.match(twice.stderr, /number/);
  assert.equal(bytes(t.file), before);
});

test("apply: when the log cannot be written, the edits already in the files are named, and no other file is changed", () => {
  // the log fails for good from its second write on; then the text of the second file and the log both fail
  for (const [at, more, second] of [["applied.json", { BREAK_FROM: "2" }, /#2 failed: writing the log failed/], [".tmp", { BREAK_FROM: "4" }, /#2 failed: writing the file failed/]]) {
    const dir = tmp();
    const files = ["one.md", "two.md", "three.md"].map((name) => fileWith(dir, name, "In order to change the room, open it.\n"));
    const editsPath = join(dir, "edits.json");
    writeFileSync(editsPath, JSON.stringify({ snapshots: Object.fromEntries(files.map((f) => [f.file, f.snap])), edits: files.map((f, i) => ({ n: i + 1, file: f.file, ...FILLER })) }));
    const r = run("edits.mjs", ["apply", `--edits=${editsPath}`, `--log=${join(dir, "applied.json")}`], broken(at, "full", more));
    assert.equal(r.status, 2);
    assert.match(r.stdout, /#1 applied/);
    assert.match(r.stdout, second);
    assert.match(r.stdout, /#3 not reached/);
    assert.match(r.stdout, /Applied 1 of 3/);
    assert.match(r.stderr, /ENOSPC/);
    assert.deepEqual(files.map((f) => read(f.file).startsWith("To change")), [true, false, false]);
  }
});

test("apply: Markdown: a heading that something finds by its words keeps them", () => {
  const doc = "# Guide\n\nSee [the limits](#the-limits).\n\n## The limits\n\nText.\n\n## The rooms\n\nText two.\n";
  const spec = "### Requirement: Room quota\n\nThe quota SHALL hold.\n\n#### Scenario: Over the quota\n\n- **WHEN** a file is added\n";
  eachCase(".md", [
    ["a heading a link of the file leads to", doc, "## The limits", "## Our limits", "protect"],
    ["another heading", doc, "## The rooms", "## Our rooms", "applied"],
    ["a requirement", spec, "Room quota", "Quota of a room", "protect"],
    ["a scenario", spec, "Over the quota", "Past the quota", "protect"],
    ["the text under it", spec, "a file is added", "a new file is added", "applied"],
  ]);
});

test("apply: Markdown: an edit makes no code block and no break out of a text", () => {
  const doc = "Open the room and read the files.\n\nNext.\n";
  eachCase(".md", [
    ["indented code", doc, "room and read", "room.\n\n    Read", "protect"],
    ["a fence", doc, "read the files.", "read:\n```\nthe files.\n```", "protect"],
    ["a break", doc, "the files.", "the files.\n\n* * *", "protect"],
    ["wrapped", doc, "room and read", "room\nand read", "applied"],
  ]);
});

test("apply: Markdown: an image stays an image, and a table cell stays in its column", () => {
  const table = "| Name | Meaning |\n|---|---|\n| Room | A place for the files of a team |\n";
  eachCase(".md", [
    ["an image made a link", "Open ![the room](x.png) now.\n", "Open ![the", "Open [the", "protect"],
    ["a reference image made a link", "Open ![the room][r] now.\n\n[r]: x.png\n", "Open ![the", "Open [the", "protect"],
    ["the words of an image", "Open ![the room](x.png) now.\n", "Open ![the", "See ![the", "applied"],
    ["a cell broken over two lines", table, "| Room | A place", "| Room |\nA place", "protect"],
    ["the words of a cell", table, "A place for", "The place for", "applied"],
  ]);
});

test("apply: Markdown: what formats.md lists as not noticed", () => {
  eachCase(".md", [
    ["emphasis removed", "Open **the room** now.\n", "**the room**", "the room", "applied"],
    ["half of an emphasis removed", "Open *now* or later.\n", "*now*", "now*", "applied"],
    ["an HTML tag without its pair", "Open <b>the room</b> now.\n", "room</b> now", "room now", "applied"],
    ["a strike-through removed", "Open ~~the room~~ now.\n", "~~the room~~", "the room", "applied"],
    ["a line break in an address in angle brackets", "Open [it](<my room.md>) now.\n", "<my room", "<my\nroom", "applied"],
    ["a blank line after a block removed", "| A | B |\n|---|---|\n| c | dd |\n\nNext text.\n", "dd |\n", "dd |", "applied"],
    ["a hard line break removed", "Open the room.  \nRead it.\n", "room.  \nRead", "room.\nRead", "applied"],
    ["a heading with an emoji", "See [it](#-the-limits).\n\n## \u{1F680} The limits\n", "The limits", "Our limits", "applied"],
    ["a heading with a link", "See [it](#the-limits).\n\n## [The limits](https://a.example)\n", "The limits", "Our limits", "applied"],
    ["a heading with a character reference", "See [it](#rooms--files).\n\n## Rooms &amp; files\n", "Rooms &amp;", "Folders &amp;", "applied"],
    ["a link in another case", "See [it](#The-Limits).\n\n## The limits\n", "The limits", "Our limits", "applied"],
    ["a percent-encoded link", "See [it](#caf%C3%A9-rooms).\n\n## Caf\u00e9 rooms\n", "rooms\n", "halls\n", "applied"],
    ["a heading in a quote", "See [it](#the-limits).\n\n> ## The limits\n", "The limits", "Our limits", "applied"],
    ["the first of two equal headings", "See [it](#the-limits).\n\n### The limits\n\n## The Limits\n", "### The limits", "### Our limits", "applied"],
  ]);
});

test("apply: HTML: a UI string is guarded in every way its class is quoted", () => {
  eachCase(".html", ['class="ui"', "class='ui'", "class=ui", 'CLASS="ui"', "data-class=x class = 'big ui'"].map((c) => [c, `<p>Press <span ${c}>Create backup</span> now.</p>\n`, "Create backup", "Make a backup", "protect"]));
  eachCase(".html", [["data-class", '<p>Press <span data-class="ui">Create backup</span> now.</p>\n', "Create backup", "Make a backup", "applied"]]);
});

test("apply: HTML: an alt text stays within its attribute, in every way it is quoted", () => {
  const img = (alt) => `<p>Text.</p>\n<img alt=${alt} src=x.png>\n<p>More.</p>\n`;
  eachCase(".html", [
    ["no quotes, two words", img("Settings"), "alt=Settings", "alt=Room settings", "protect"],
    ["no quotes, one word", img("Settings"), "alt=Settings", "alt=Options", "applied"],
    ["quotes added", img("Settings"), "alt=Settings", 'alt="Room settings"', "applied"],
    ["a pair of single quotes", img("'The settings'"), "The settings", "The 'room' settings", "protect"],
    ["a pair of double quotes", img('"The settings"'), "The settings", 'The "room" settings', "protect"],
    ["the tag closed", '<p>Text.</p>\n<img src=x.png alt="The settings">\n', "The settings", 'The "> settings', "protect"],
    // the old value stays, and the new words fall outside it
    ["no quotes, a word added", img("Settings"), "Settings", "Settings page", "protect"],
    ["no quotes, words added with the name", img("Settings"), "alt=Settings", "alt=Settings of the room", "protect"],
    ["double quotes ended after the old words", img('"The settings"'), "The settings", 'The settings" of "rooms', "protect"],
    ["single quotes ended after the old words", img("'The room'"), "The room", "The room' and 'menu", "protect"],
    ["the tag closed after the old words", '<p>Text.</p>\n<img src=x.png alt="The settings">\n', "The settings", 'The settings"> of rooms', "protect"],
    ["the tag closed after the old words, single quotes", "<p><img src=x.png alt='The room'> More.</p>\n", "The room", "The room'> of a team", "protect"],
    ["the tag closed after the old words, double quotes", '<p><img src=x.png alt="The room"> More.</p>\n', "The room", 'The room"> of a team', "protect"],
    ["the tag closed after the old words, was from the name on", '<p><img src=x.png alt="The room"> More.</p>\n', 'alt="The room"', 'alt="The room"> of a team', "protect"],
    ["the words and the text after the tag at once", '<p><img src=x.png alt="The room"> More.</p>\n', 'The room"> More', 'Big room"> Less', "protect"],
    ["the tag closed after the old word, no quotes", "<p><img src=x.png alt=Settings> More.</p>\n", "Settings", "Settings> page", "protect"],
    ["the text right after the tag", "<p><img src=x.png alt=Settings>More.</p>\n", "Settings>More", "Settings>Some more", "applied"],
    ["texts on both sides of an image", '<p>One <img alt=Settings src=x.png> two.</p>\n', "One <img alt=Settings src=x.png> two", "First <img alt=Settings page src=x.png> second", "protect"],
    ["texts on both sides, the image kept", '<p>One <img alt=Settings src=x.png> two.</p>\n', "One <img alt=Settings src=x.png> two", "First <img alt=Settings src=x.png> second", "applied"],
    ["plain words", img('"The settings"'), "The settings", "The room settings", "applied"],
    ["a word added in quotes", img('"The settings"'), "The settings", "The settings page", "applied"],
    ["the other quote", img('"The settings"'), "The settings", "The 'room' settings", "applied"],
    ["the text next to it", img('"The settings"'), "More.", "More text.", "applied"],
    ["the text before it", img('"The settings"'), "Text.", "Some text.", "applied"],
  ]);
});

test("a link definition of any form is no text, and its address is guarded", () => {
  eachCase(".md", [
    ["an address with spaces", "See [g].\n\n[g]: <Old guide of rooms.md>\n", "Old guide", "Older guide", "outside"],
    ["an escaped quote in the title", 'See [g].\n\n[g]: https://a.example/x "A \\"b\\" c"\n', "a.example/x", "a.example/y", "outside"],
    ["a bracket in the label", "See [g\\]h].\n\n[g\\]h]: https://a.example/x\n", "a.example/x", "a.example/y", "outside"],
  ]);
});

test("apply: a link to the file still leads to it after a write", { skip: process.platform === "win32" && "links to files need a privilege on Windows" }, () => {
  const s = setup([FILLER]);
  const link = join(s.dir, "link.md");
  symlinkSync(s.file, link);
  apply(s);
  assert.equal(realpathSync(link), realpathSync(s.file));
  assert.equal(read(link), bytes(s.file));
});

test("apply: a file another program has open is tried again, then given up with its text whole", () => {
  for (const [times, status, expected] of [[2, 0, "applied"], [1000, 2, "failed"]]) {
    const s = setup([FILLER]);
    const source = bytes(s.file);
    assert.equal(run("edits.mjs", ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`], broken("doc.md", String(times))).status, status);
    assert.deepEqual(statuses(s), [expected]);
    assert.equal(bytes(s.file) === source, status === 2);
    assert.deepEqual(readdirSync(s.dir).sort(), ["applied.json", "before.json", "doc.md", "edits.json"]);
  }
});

test("a file another program holds for a moment when it is compared is tried again, on apply and on revert", () => {
  const s = setup([FILLER]);
  const source = bytes(s.file);
  assert.equal(run("edits.mjs", ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`], broken("doc.md", "", { BREAK_READS: "2" })).status, 0);
  assert.deepEqual(statuses(s), ["applied"]);
  assert.equal(run("edits.mjs", ["revert", `--log=${s.log}`], broken("doc.md", "", { BREAK_READS: "2" })).status, 0);
  assert.equal(bytes(s.file), source);
});

test("apply: a file saved between two tries to replace it is kept", () => {
  const s = setup([FILLER]);
  const source = bytes(s.file);
  const r = run("edits.mjs", ["apply", `--edits=${s.editsPath}`, `--log=${s.log}`], broken("doc.md", "1", { BREAK_FILE: s.file }));
  assert.equal(r.status, 2);
  assert.match(r.stdout, /#1 failed.*changed during the run/);
  assert.equal(bytes(s.file), source + "Saved by hand.\n");
});

test("apply: an edit that merges, removes or splits paragraphs is refused, as SKILL.md says", () => {
  const html = "<html><body>\n<p>The room is open.</p>\n<p>The file is here.</p>\n<p>One line.</p><p>Two lines.</p>\n</body></html>\n";
  eachCase(".html", [
    ["merged", html, "open.</p>\n<p>The file", "open. The file", "outside"],
    ["merged on one line", html, "One line.</p><p>Two", "One line. Two", "protect"],
    ["removed", html, "<p>The file is here.</p>", "", "rejected"],
    ["removed on one line", html, "One line.</p><p>Two lines.", "One line.", "protect"],
    ["split", html, "The room is open.", "The room.</p><p>It is open.", "protect"],
  ]);
  eachCase(".md", [
    ["merged", "The room is open.\n\nThe file is here.\n", "open.\n\nThe file", "open. The file", "outside"],
    ["split", "The room is open.\n", "The room is open.", "The room.\n\nIt is open.", "protect"],
    ["a number in digits written with a separator", "It holds 1000 files.\n", "1000 files", "1,000 files", "protect"],
    ["a number written as a word", "It holds 5 files.\n", "5 files", "five files", "protect"],
  ]);
});

test("apply: C#: a name in backticks is guarded in a doc comment and in a [SwaggerResponse]", () => {
  const cs = "/// <remarks>Pass `ownerId` here, see `GET\n/// api/2.0/files/{id}` first.</remarks>\n[SwaggerResponse(200, \"The `total` field\")]\npublic int A;\n";
  eachCase(".cs", [
    ["another name in a comment", cs, "`ownerId`", "`roomId`", "protect"],
    ["another name in a response", cs, "`total`", "`count`", "protect"],
    ["the backticks lost", cs, "`ownerId`", "ownerId", "protect"],
    ["backticks added", cs, "field\"", "`field`\"", "protect"],
    ["a route on two lines joined", cs, "`GET\n/// api/2.0/files/{id}`", "`GET api/2.0/files/{id}`", "applied"],
    ["the words around", cs, "Pass `ownerId` here", "Send `ownerId` here", "applied"],
    ["a backtick without its pair is text", "/// <remarks>The ` sign is here.</remarks>\npublic int A;\n", "is here", "stands here", "applied"],
  ]);
});
