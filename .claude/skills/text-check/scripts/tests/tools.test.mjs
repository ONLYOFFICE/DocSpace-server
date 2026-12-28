// Characterization tests of the outside tools (dependency-behaviour.md §1): what Vale with the
// Microsoft style, textstat and vacuum answer with the options tools.mjs uses. A test whose tool is
// not installed is skipped, and a missing tool is reported as MISSING, never as a failure.

import { test } from "node:test";
import assert from "node:assert/strict";
import { join } from "node:path";
import { existsSync, writeFileSync } from "node:fs";
import { read, run, tmp, SKILL } from "./helpers.mjs";
import { findVale, valeStylesPath, runVale, VALE_CANARY, findTextstatPython, runTextstat, textstatCanary, findVacuum, runVacuum, VACUUM_ARGS, run as runTool } from "../tools.mjs";

const vale = findVale();
const valeReady = vale && existsSync(join(valeStylesPath(vale) || "?", "Microsoft"));
const textstat = findTextstatPython().python;
const vacuum = findVacuum();
const skip = (ok, name) => (ok ? false : `${name} not installed`);

const prose = (text, line, section = "s") => ({ kind: "prose", parts: [text], line, section });

test("Vale: the canary is flagged by the Microsoft style, a clean sentence is not", { skip: skip(valeReady, "Vale with the Microsoft style") }, () => {
  const r = runVale([prose("The service sends the file to the room.", 1), prose(VALE_CANARY, 3)], "en", tmp());
  assert.equal(r.status, "ok");
  assert.deepEqual(r.alerts.map((a) => a.check).sort(), ["Microsoft.Foreign", "Microsoft.Wordiness"]);
  assert.ok(r.alerts.every((a) => a.block === 1 && a.line === 3 && a.section === "s"));
});

test("Vale: a ⟦ ⟧ token goes to Vale as a code span and is not checked", { skip: skip(valeReady, "Vale with the Microsoft style") }, () => {
  const r = runVale([{ kind: "prose", parts: ["Call ", { protect: "utilize e.g." }, " now."], line: 1, section: "" }], "en", tmp());
  assert.deepEqual(r.alerts, []);
});

test("Vale: a relative --work folder still runs the check", { skip: skip(valeReady, "Vale with the Microsoft style") }, () => {
  const dir = tmp();
  writeFileSync(join(dir, "doc.md"), "Utilize the settings.\n");
  const r = run("measure.mjs", ["doc.md", "--lang=en", "--work=w/tools"], { cwd: dir });
  assert.match(r.stdout, /Vale: \d+ alert/);
  assert.doesNotMatch(r.stdout, /Vale: FAILED/);
});

test("Vale: a check never syncs the style; with no Microsoft folder in the StylesPath it reports Vale missing", { skip: skip(vale, "Vale") }, () => {
  const styles = tmp();
  const saved = process.env.TEXT_CHECK_VALE_STYLES;
  process.env.TEXT_CHECK_VALE_STYLES = styles;
  try {
    const r = runVale([prose(VALE_CANARY, 1)], "en", tmp());
    assert.equal(r.status, "missing");
    assert.match(r.note, /not synced/);
    assert.ok(!existsSync(join(styles, "Microsoft")), "the check synced the style");
  } finally {
    if (saved === undefined) delete process.env.TEXT_CHECK_VALE_STYLES;
    else process.env.TEXT_CHECK_VALE_STYLES = saved;
  }
});

test("Vale and textstat: another language is skipped, not run", () => {
  assert.equal(runVale([prose("Text.", 1)], "de", tmp()).status, "skipped");
  assert.equal(runTextstat("Text.", "de").status, "skipped");
});

test("textstat: the numbers of a fixed text (en_US)", { skip: skip(textstat, "textstat") }, () => {
  const r = runTextstat("The service sends the file to the room. The owner reads it.", "en");
  assert.equal(r.status, "ok");
  assert.deepEqual(r.numbers, { fkgl: 0.5, fre: 102, fog: 2.4 });
});

test("textstat: list items without a full stop are separate sentences", { skip: skip(textstat, "textstat") }, () => {
  const dir = tmp();
  const file = join(dir, "doc.md");
  writeFileSync(file, Array.from({ length: 12 }, (_, i) => `- the room keeps file number ${i}`).join("\n") + "\n");
  const r = run("measure.mjs", [file, "--lang=en", "--work=" + join(dir, "w")]);
  const fkgl = Number(r.stdout.match(/textstat: FKGL ([\d.]+)/)[1]);
  assert.ok(fkgl < 6, `FKGL ${fkgl}: the items ran together`);
});

test("vacuum: only findings about descriptions and summaries are kept", { skip: skip(vacuum, "vacuum") }, () => {
  const dir = tmp();
  const doc = join(dir, "doc.json");
  writeFileSync(doc, JSON.stringify({
    openapi: "3.0.1",
    info: { title: "x", version: "1", description: "API." },
    paths: {
      "/a": { get: { operationId: "a", summary: "Get a", description: "Gets a.", responses: { 200: { description: "OK" } } } },
      "/b": { get: { operationId: "b", responses: { 200: { description: "OK" } } } },
    },
  }));
  const r = runVacuum(doc, dir);
  assert.equal(r.status, "ok");
  assert.ok(r.findings.some((f) => f.code === "operation-description" && f.path === "paths./b.get"));
  assert.ok(r.findings.every((f) => /description|summary/i.test(f.code + f.path)));
});

test("vacuum: spectral-report accepts --no-update-check and refuses a flag it does not know", { skip: skip(vacuum, "vacuum") }, () => {
  // that vacuum then stays off the network cannot be shown offline; the flag is the one its --help names
  const dir = tmp();
  const doc = join(dir, "doc.json");
  writeFileSync(doc, JSON.stringify({ openapi: "3.0.1", info: { title: "x", version: "1" }, paths: {} }));
  assert.ok(VACUUM_ARGS.includes("--no-update-check"));
  // the wrapper of tools.mjs starts a vacuum.cmd too; a vacuum that did not start refuses nothing
  const ok = runTool(vacuum, [...VACUUM_ARGS, doc]);
  assert.equal(ok.error, undefined);
  assert.equal(ok.status, 0, ok.stderr);
  const bad = runTool(vacuum, ["spectral-report", "--no-such-flag", "-q", "-n", "-o", doc]);
  assert.equal(bad.error, undefined);
  assert.equal(typeof bad.status, "number");
  assert.notEqual(bad.status, 0);
  assert.match(bad.stderr + bad.stdout, /unknown flag: --no-such-flag/);
});

test("Vale: .vale.ini pins a release of the Microsoft style", () => {
  assert.match(read(join(SKILL, "vale", ".vale.ini")), /^Packages = https:\/\/github\.com\/vale-cli\/Microsoft\/releases\/download\/v\d+\.\d+\.\d+\/Microsoft\.zip$/m);
});

test("a tool that is not there is MISSING, and the check still exits 0", () => {
  const env = { ...process.env, PATH: "", Path: "", VALE_BIN: "", VACUUM_BIN: "", TEXTSTAT_PYTHON: "" };
  delete env.Path;
  env.PATH = "";
  const r = run("tools.mjs", ["--check"], { env });
  assert.equal(r.status, 0, r.stderr);
  assert.match(r.stdout, /MISSING TOOLS: Vale, textstat, vacuum/);
  assert.doesNotMatch(r.stdout, /FAILED TOOLS/);
});

test("textstat: one that answers with other numbers for the canary is FAILED", () => {
  assert.equal(textstatCanary({ fkgl: 0.5, fre: 102, fog: 2.4 }), true);
  for (const numbers of [{ fkgl: 0, fre: 0, fog: 0 }, { fkgl: 0.5, fre: 102 }, { fkgl: 0.5, fre: 60, fog: 2.4 }, null, {}]) assert.equal(textstatCanary(numbers), false);
  // an interpreter that prints zeros whatever it is asked
  const dir = tmp();
  const windows = process.platform === "win32";
  const fake = join(dir, windows ? "python.cmd" : "python");
  writeFileSync(fake, windows ? '@echo {"fkgl":0,"fre":0,"fog":0}\r\n' : '#!/bin/sh\necho \'{"fkgl":0,"fre":0,"fog":0}\'\n', { mode: 0o755 });
  const r = run("tools.mjs", ["--check"], { env: { ...process.env, TEXTSTAT_PYTHON: fake, VALE_BIN: "", VACUUM_BIN: "" } });
  assert.match(r.stdout, /textstat +failed/);
  assert.match(r.stdout, /FAILED TOOLS:.*textstat/);
  // and in a measure: its numbers are dropped
  const doc = join(dir, "doc.md");
  writeFileSync(doc, "The owner opens the room.\n");
  const m = run("measure.mjs", [doc, "--lang=en", `--work=${dir}`], { env: { ...process.env, TEXTSTAT_PYTHON: fake, VALE_BIN: "", VACUUM_BIN: "" } });
  assert.match(m.stdout, /textstat.*FAILED/);
  assert.doesNotMatch(m.stdout, /FKGL 0/);
});

test("vacuum: one that answers but finds nothing in the canary has checked nothing: failed, not ok", () => {
  const dir = tmp();
  const windows = process.platform === "win32";
  const fake = join(dir, windows ? "vacuum.cmd" : "vacuum");
  writeFileSync(fake, windows ? "@echo []\r\n" : "#!/bin/sh\necho '[]'\n", { mode: 0o755 });
  const doc = join(dir, "doc.json");
  writeFileSync(doc, "{}");
  const saved = process.env.VACUUM_BIN;
  process.env.VACUUM_BIN = fake;
  try {
    const r = runVacuum(doc, dir);
    assert.equal(r.status, "failed");
    assert.match(r.note, /the canary .* checked nothing/);
  } finally {
    if (saved === undefined) delete process.env.VACUUM_BIN;
    else process.env.VACUUM_BIN = saved;
  }
});

test("a cmd shim is not started with an argument the shell would read as a command", () => {
  const r = runTool(join(tmp(), "tool.cmd"), ["a.json&calc"]);
  assert.match(r.error?.message ?? "", /is a cmd shim/);
});
